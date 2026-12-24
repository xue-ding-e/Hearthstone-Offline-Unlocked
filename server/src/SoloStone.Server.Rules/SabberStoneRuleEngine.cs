using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Rules;

// Each instance describes one committed decision boundary. Never process a client-constructed PlayerTask.
public sealed class SabberStoneRuleEngine : IRuleEngine
{
    private readonly Game game;
    private readonly PlayerSeatSetup[] players;
    private readonly IReadOnlyList<PendingDecision> decisions;
    private readonly SideDto[] sides;
    private readonly int waitingFor;
    private readonly int[]? firstKeep;

    internal SabberStoneRuleEngine(FormatConfig config, long seed, PlayerSeatSetup one, PlayerSeatSetup two)
        : this(Start(config, seed, one, two), [one, two]) { }

    private SabberStoneRuleEngine((Game Game, DeckOrder Shuffled) opening, PlayerSeatSetup[] players)
        : this(opening.Game, players) => InitialShuffle = opening.Shuffled;

    internal static (Game Game, DeckOrder Shuffled) Start(FormatConfig format, long seed, PlayerSeatSetup one, PlayerSeatSetup two)
    {
        var a = Cards.FromId(one.HeroId);
        var b = Cards.FromId(two.HeroId);
        var opening = new Game(new GameConfig
        {
            Player1Name = one.DisplayName, Player2Name = two.DisplayName,
            Player1HeroCard = a, Player1HeroClass = a.Class, Player1Deck = one.DeckCardIds.Select(Cards.FromId).ToList(),
            Player2HeroCard = b, Player2HeroClass = b.Class, Player2Deck = two.DeckCardIds.Select(Cards.FromId).ToList(),
            Player1Sideboards = one.Sideboards, Player2Sideboards = two.Sideboards,
            FormatType = format.Format, PoolFormat = format.Pool, RandomSeed = seed,
            Shuffle = true, SkipMulligan = false, History = true, Logging = false,
            EnableCorpses = format.Format != FormatType.FT_CLASSIC
        });
        var shuffled = EngineDeckOrder.Start(opening);
        return (opening, shuffled ?? throw new MatchException("missing_shuffle"));
    }

    private SabberStoneRuleEngine(Game game, PlayerSeatSetup[] players, int waitingFor = 0, int[]? firstKeep = null)
    {
        this.game = game;
        this.players = players;
        this.firstKeep = firstKeep;
        this.waitingFor = waitingFor;
        decisions = game.GetPendingDecisions();
        (Phase, ActiveSeat) = DecisionState(game, decisions);
        Order = EngineDeckOrder.Read(game);
        sides = [VisibleSide(game.Player1), VisibleSide(game.Player2)];
    }

    public DeckOrder Order { get; }
    public DeckOrder? InitialShuffle { get; }
    public int Turn => game.Turn;
    public MatchPhase Phase { get; }
    public int ActiveSeat { get; }

    internal static (MatchPhase Phase, int ActiveSeat) DecisionState(Game game, IReadOnlyList<PendingDecision> pending)
    {
        if (game.State == State.COMPLETE) return (MatchPhase.Finished, 0);
        if (pending.Count == 0) throw new MatchException("unsupported_choice");
        if (pending.Any(d => d.Kind == DecisionKind.Mulligan)) return (MatchPhase.Mulligan, 0);
        var phase = pending.Any(d => d.Kind != DecisionKind.Options) ? MatchPhase.Choice : MatchPhase.MainTurn;
        return (phase, pending[0].ControllerId == game.Player1.Id ? 1 : 2);
    }
    public int? WinnerSeat => game.Player1.PlayState == PlayState.WON ? 1 : game.Player2.PlayState == PlayState.WON ? 2 : null;

    private static Controller Owner(Game game, int seat) => seat switch
    {
        1 => game.Player1, 2 => game.Player2, _ => throw new MatchException("invalid_seat")
    };

    private static EntityViewDto Entity(IPlayable p, string zone) =>
        new(p.Id, p.Card.Id, p.Card.Name ?? p.Card.Id, zone, p.Controller.PlayerId,
            p is ICharacter body ? body.AttackDamage : p is Weapon w ? w.AttackDamage : 0,
            p is ICharacter target ? target.Health : p is BoardObject location ? location.Durability :
                p is Weapon weapon ? weapon.Durability : 0,
            p is ICharacter creature ? creature.BaseHealth : 0, p.Cost, p.IsExhausted,
            p is Minion { HasTaunt: true }, p is Minion { HasDivineShield: true },
            p is Hero hero ? hero.Armor : 0, p.Card.Text);

    private static SideDto VisibleSide(Controller p) => new(p.PlayerId, p.Name, Entity(p.Hero, "hero"),
        Entity(p.Hero.HeroPower, "hero_power"), p.Hero.Weapon == null ? null : Entity(p.Hero.Weapon, "weapon"),
        p.HandZone.Count, p.DeckZone.Count, p.SecretZone.Count, p.RemainingMana, p.BaseMana,
        p.BoardZone.Slots.Select(card => Entity(card, "board")).ToList().AsReadOnly());

    private PendingDecision? Pending(int seat) => waitingFor != 0 && waitingFor != seat ? null :
        decisions.SingleOrDefault(d => d.ControllerId == Owner(game, seat).Id);

    internal static LegalActionDto Map(DecisionOption option)
    {
        var kind = option.TaskType switch
        {
            PlayerTaskType.END_TURN => ClientActionKind.EndTurn,
            PlayerTaskType.PLAY_CARD => ClientActionKind.PlayCard,
            PlayerTaskType.MINION_ATTACK or PlayerTaskType.HERO_ATTACK => ClientActionKind.Attack,
            PlayerTaskType.HERO_POWER => ClientActionKind.HeroPower,
            PlayerTaskType.TRADE_CARD => ClientActionKind.Trade,
            PlayerTaskType.PREPARE_CARD => ClientActionKind.Prepare,
            PlayerTaskType.ACTIVATE_LOCATION => ClientActionKind.ActivateLocation,
            PlayerTaskType.ACTIVATE_OLD_GOD => ClientActionKind.ActivateOldGod,
            _ => throw new MatchException("unsupported_action")
        };
        return new(kind, option.EntityId, option.TargetId, Math.Max(0, option.ZonePosition), option.BranchIndex);
    }

    public RuleView View(int seat)
    {
        var player = Owner(game, seat);
        var decision = Pending(seat);
        var actions = new List<LegalActionDto>();
        var offers = new List<EntityViewDto>();
        var mulligan = new List<int>();
        if (Phase != MatchPhase.Finished) actions.Add(new(ClientActionKind.Concede));
        if (decision?.Kind == DecisionKind.Mulligan)
        {
            actions.Add(new(ClientActionKind.Mulligan));
            // ChoiceMulligan always retains the Coin. Keep it in hand, but never
            // offer it as a replacement in a desktop, native or mobile player view.
            // The underlying keep-list stays compatible with older match journals.
            mulligan.AddRange(decision.Options.Select(o => o.EntityId)
                .Where(id => game.IdEntityDic[id].Card.Id != "GAME_005"));
        }
        else if (decision?.Kind == DecisionKind.Options)
        {
            actions.AddRange(decision.Options.Select(Map).Distinct());
        }
        else if (decision != null)
        {
            foreach (var o in decision.Options)
            {
                if (!game.IdEntityDic.TryGetValue(o.EntityId, out var card))
                    throw new MatchException("unsupported_choice");
                offers.Add(Entity(card, "choice"));
                actions.Add(new(ClientActionKind.Choose, ChoiceEntityId: o.OptionId));
            }
        }
        var view = new PlayerViewDto(seat, players[seat - 1].PlayerId, sides[seat - 1], sides[2 - seat],
            player.HandZone.Select(p => Entity(p, "hand")).ToList().AsReadOnly(), mulligan.AsReadOnly(), offers.AsReadOnly(),
            player.SecretZone.Select(p => Entity(p, "secret")).ToList().AsReadOnly());
        return new(view, actions.AsReadOnly());
    }

    public RuleStep Advance(int seat, ClientActionDto action)
    {
        if (Phase == MatchPhase.Finished || !View(seat).Actions.Any(action.Matches)
            || action.MulliganEntityIds == null || action.Kind != ClientActionKind.Mulligan && action.MulliganEntityIds.Count != 0)
            throw new MatchException("illegal_action");
        var decision = Pending(seat);
        int[]? keep = null;
        if (action.Kind == ClientActionKind.Mulligan)
        {
            var replace = action.MulliganEntityIds.ToHashSet();
            if (replace.Count != action.MulliganEntityIds.Count) throw new MatchException("duplicate_mulligan_entity");
            var offered = decision!.Options.Select(o => o.EntityId).ToArray();
            if (!replace.IsSubsetOf(offered)) throw new MatchException("invalid_mulligan_entity");
            keep = offered.Where(id => !replace.Contains(id)).ToArray();
            if (firstKeep == null)
                return new(new SabberStoneRuleEngine(game, players, 3 - seat, keep), []);
        }

        try
        {
            long start = game.HistoryFacts.RecordCount;
            // CloneBoundary keeps suspended choices, including nested Discover / Adapt effects.
            // Snapshot persistence has stricter continuation requirements than an in-memory decision.
            var next = game.CloneExact(history: true);
            void Answer(PendingDecision d, int[] selected)
            {
                if (!next.TryAnswer(new DecisionAnswer(d.Id, d.ControllerId, selected), out _))
                    throw new MatchException("illegal_action");
            }
            switch (action.Kind)
            {
                case ClientActionKind.Concede:
                    if (!next.Process(ConcedeTask.Any(Owner(next, seat)))) throw new MatchException("illegal_action");
                    break;
                case ClientActionKind.Mulligan:
                    // Resolve in absolute seat order, independent of the order in which the two packets arrived.
                    foreach (int s in new[] { 1, 2 })
                        Answer(decisions.Single(d => d.ControllerId == Owner(next, s).Id), s == seat ? keep! : firstKeep!);
                    if (next.Step != Step.BEGIN_MULLIGAN || next.Player1.MulliganState != Mulligan.DONE
                        || next.Player2.MulliganState != Mulligan.DONE) throw new MatchException("mulligan_failed");
                    next.MainBegin();
                    break;
                case ClientActionKind.Choose:
                    Answer(decision!, [action.ChoiceEntityId]);
                    break;
                default:
                    Answer(decision!, [decision!.Options.First(o => action.Matches(Map(o))).OptionId]);
                    break;
            }
            var updated = new SabberStoneRuleEngine(next, players);
            return new(updated, PublicEvents.Build(game, next, start, seat, action, updated.WinnerSeat));
        }
        catch (MatchException) { throw; }
        catch (NotSupportedException) { throw new MatchException("unsupported_effect"); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"Rule application failed at turn {Turn} for {action.Kind} ({ex.GetType().Name}).");
            throw new MatchException("rule_engine_error");
        }
    }
}
