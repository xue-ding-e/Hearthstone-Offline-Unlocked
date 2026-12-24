using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using EngineGame = SabberStoneCore.Model.Game;
using Controller = SabberStoneCore.Model.Entities.Controller;
using State = SabberStoneCore.Enums.State;

// Compiled only by the private operator project, never by the client plugin. The normal room remains
// the authority. An instance follows accepted moves for one viewer and never drives the other seat.
public sealed partial class NativeMatch
{
    internal sealed class PlatformView : IBoardProjection
    {
        private readonly NativeMatch match;
        private readonly List<BoardPacketDto> pending = [];
        private readonly ClientActionDto[] mulligans = new ClientActionDto[2];
        private PowerEntityChoices opposingPrompt;
        private int bytes;
        private EngineGame Game => match.Game;
        public DeckOrder Order => EngineDeckOrder.Read(Game);
        public int Turn => Game.Turn;
        public (MatchPhase Phase, int ActiveSeat) Decision
        {
            get
            {
                var state = SabberStoneRuleEngine.DecisionState(Game, Game.GetPendingDecisions());
                if (state.ActiveSeat == match.LocalSeat &&
                    (state.Phase == MatchPhase.Choice && match.humanChoices == null ||
                     state.Phase == MatchPhase.MainTurn && match.humanOptions == null))
                    throw new MatchException("board_input_missing");
                return state;
            }
        }
        public int? Winner => Game.Player1.PlayState == PlayState.WON ? 1 :
            Game.Player2.PlayState == PlayState.WON ? 2 : null;

        internal PlatformView(EngineGame game, int seat)
        {
            match = new NativeMatch(Capture) { Game = game, localSeat = seat, hotSeat = true };
            match.opponentDealtIds = match.OtherSeat.HandZone.Select(p => p.Id).ToHashSet();
            match.opponentCoinId = match.OtherSeat.HandZone.Where(p => p.Card.Id == "GAME_005" &&
                p[GameTag.CREATOR] == match.OtherSeat.PlayerId).Select(p => p.Id).SingleOrDefault();
            match.SendHistory(game.PowerHistory.Last);
            PromptOther();
            match.SendHumanChoice();
        }

        private void Capture(int id, IProtoBuf packet)
        {
            if (id is not (13 or 14 or 17 or 19) || pending.Count >= 80)
                throw new InvalidDataException("unexpected_board_packet");
            int size = checked((int)packet.GetSerializedSize());
            if (size <= 0 || size > BoardContract.MaxBytes - bytes)
                throw new InvalidDataException("board_frame_too_large");
            using var stream = new MemoryStream(size);
            packet.Serialize(stream);
            if (stream.Length != size) throw new InvalidDataException("board_packet_size");
            bytes += size;
            pending.Add(new(id, stream.ToArray()));
        }

        public BoardPacketDto[] TakePackets()
        {
            var result = pending.ToArray();
            pending.Clear();
            bytes = 0;
            return result;
        }

        private void PromptOther()
        {
            var choice = match.OtherSeat.Choice;
            if (choice == null || choice.ChoiceType != ChoiceType.MULLIGAN &&
                choice.ChoiceAction != SabberStoneCore.Model.ChoiceAction.REWIND) return;
            opposingPrompt = PowerChoicesBuilder.EntityChoices(Game, choice);
            match.send(17, match.ToNativeChoice(opposingPrompt));
        }

        private void Prompt()
        {
            if (Game.State == State.COMPLETE) return;
            if (match.HumanSeat.Choice != null) match.SendHumanChoice();
            else if (match.OtherSeat.Choice != null) PromptOther();
            else if (Game.CurrentPlayer == match.HumanSeat) match.SendHumanOptions();
        }

        private static bool SameTask(DecisionOption option, PlayerTask task) =>
            option.TaskType == task.PlayerTaskType && option.EntityId == SourceId(task) &&
            option.TargetId == (task.ActionTarget?.Id ?? 0) && option.BranchIndex == task.ChooseOne &&
            option.ZonePosition == (task is PlayCardTask play ? play.ZonePosition : -1);

        public ClientActionDto Resolve(BoardInputDto input)
        {
            if (input.Kind == "concede") return new() { Kind = ClientActionKind.Concede };
            var who = match.HumanSeat;
            var current = Game.GetPendingDecisions().Single(d => d.ControllerId == who.Id);
            if (input.Kind == "choice" && match.humanChoices is { } prompt &&
                prompt.Index == input.OptionsId && input.Picks is { } picks)
            {
                var selected = picks.Select(match.EngineReturnId).ToArray();
                if (selected.Length < prompt.CountMin || selected.Length > prompt.CountMax ||
                    selected.Distinct().Count() != selected.Length || selected.Except(prompt.Entities).Any())
                    throw new MatchException("illegal_board_input");
                if (current.Kind == DecisionKind.Mulligan)
                    return new() { Kind = ClientActionKind.Mulligan,
                        MulliganEntityIds = prompt.Entities.Except(selected).ToArray() };
                int original = match.ChoiceEngineId(selected.Single());
                return new() { Kind = ClientActionKind.Choose,
                    ChoiceEntityId = current.Options.Single(o => o.EntityId == original).OptionId };
            }
            if (input.Kind != "option" || input.Picks?.Length > 0 || current.Kind != DecisionKind.Options)
                throw new MatchException("illegal_board_input");
            var task = match.ValidateOption(input.OptionsId, input.Index, input.Target, input.Sub, input.Position);
            return current.Options.Where(o => SameTask(o, task)).Select(SabberStoneRuleEngine.Map).Distinct().Single().Intent();
        }

        public void Apply(int seat, ClientActionDto action, BoardInputDto localInput = null)
        {
            if (action.Kind == ClientActionKind.Mulligan)
            {
                if (mulligans[seat - 1] != null) throw new InvalidOperationException("duplicate_mulligan");
                mulligans[seat - 1] = action;
                if (mulligans.Any(x => x == null)) return;
                ApplyOne(Game.Player1, mulligans[0], null);
                ApplyOne(Game.Player2, mulligans[1], null);
            }
            else ApplyOne(seat == 1 ? Game.Player1 : Game.Player2, action, localInput);
            Prompt();
        }

        private void ApplyOne(Controller actor, ClientActionDto action, BoardInputDto gesture)
        {
            bool local = actor == match.HumanSeat;
            PlayerTask task;
            if (action.Kind == ClientActionKind.Concede) task = ConcedeTask.Any(actor);
            else if (action.Kind is ClientActionKind.Mulligan or ClientActionKind.Choose)
            {
                var selected = action.Kind == ClientActionKind.Mulligan
                    ? actor.Choice.Choices.Except(action.MulliganEntityIds).ToList()
                    : new List<int> { action.ChoiceEntityId };
                if (local)
                {
                    var offer = match.humanChoices;
                    var displayed = offer.Entities.Where(id => selected.Contains(match.ChoiceEngineId(id))).ToList();
                    match.CompleteHumanChoice(offer.Index, displayed, drive: false);
                    return;
                }
                task = action.Kind == ClientActionKind.Mulligan ? ChooseTask.Mulligan(actor, selected) :
                    ChooseTask.Pick(actor, selected.Single());
            }
            else
            {
                var decision = Game.GetPendingDecisions().Single(d => d.ControllerId == actor.Id);
                var branch = decision.Options.First(o => action.Matches(SabberStoneRuleEngine.Map(o)));
                task = actor.Options()[branch.OptionId];
                if (!SameTask(branch, task)) throw new InvalidOperationException("option_order_differs");
                if (local && gesture != null)
                {
                    match.humanOptions = null;
                    match.ApplyHumanOptionAndSendHistory(task, gesture.Index, gesture.Position);
                    return;
                }
            }
            if (local) match.humanOptions = null;
            match.Process(task);
            if (!local && task is ChooseTask answer && opposingPrompt != null)
            {
                match.SendChosen(opposingPrompt, answer.Choices);
                opposingPrompt = null;
            }
            if (Game.Step == Step.BEGIN_MULLIGAN && Game.Player1.MulliganState == Mulligan.DONE &&
                Game.Player2.MulliganState == Mulligan.DONE) Game.MainBegin();
            match.SendHistory(Game.PowerHistory.Last);
        }
    }
}
