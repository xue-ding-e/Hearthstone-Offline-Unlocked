using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Rules;

internal static class PublicEvents
{
    // Allowlist public facts only. Do not forward arbitrary engine history or the acting seat's payload.
    internal static IReadOnlyList<GameEventDto> Build(Game before, Game after, long cursor, int seat,
        ClientActionDto intent, int? winner)
    {
        var batch = new List<GameEventDto>();
        var visible = new HashSet<int>();
        foreach (var p in new[] { before.Player1, before.Player2, after.Player1, after.Player2 })
        {
            visible.Add(p.Hero.Id);
            visible.Add(p.Hero.HeroPower.Id);
            if (p.Hero.Weapon != null) visible.Add(p.Hero.Weapon.Id);
            visible.UnionWith(p.BoardZone.Slots.Select(x => x.Id));
        }
        int Visible(int id) => visible.Contains(id) ? id : 0;
        int SeatOf(HistoryFact fact) => fact.ControllerId == after.Player1.Id ? 1 : fact.ControllerId == after.Player2.Id ? 2 : 0;
        if (intent.Kind == ClientActionKind.PlayCard)
        {
            var source = before.IdEntityDic[intent.SourceEntityId];
            if (source.Card.IsSecret)
                batch.Add(new(0, "secret_played", seat));
            else
            {
                visible.Add(source.Id);
                batch.Add(new(0, "card_play", seat, source.Id, Visible(intent.TargetEntityId), source.Card.Id));
            }
        }
        else
        {
            string kind = intent.Kind switch
            {
                ClientActionKind.Mulligan => "mulligan_complete",
                ClientActionKind.HeroPower => "hero_power",
                ClientActionKind.EndTurn => "end_turn",
                ClientActionKind.Concede => "concede",
                ClientActionKind.Attack => "attack",
                ClientActionKind.Choose => "choice_complete",
                ClientActionKind.ActivateLocation => "location",
                ClientActionKind.ActivateOldGod => "activate",
                ClientActionKind.Trade => "trade",
                ClientActionKind.Prepare => "prepare",
                _ => "action"
            };
            batch.Add(new(0, kind, intent.Kind == ClientActionKind.Mulligan ? 0 : seat,
                Visible(intent.SourceEntityId), Visible(intent.TargetEntityId)));
        }
        foreach (var fact in after.HistoryFacts.Records.Where(f => f.Sequence > cursor))
        {
            switch (fact)
            {
                case DamageResolvedHistoryFact d when Visible(d.VictimId) != 0:
                    batch.Add(new(0, "damage", SeatOf(d), Visible(d.SourceId), d.VictimId, Amount: d.Amount));
                    break;
                case MinionSummonedFact summon when Visible(summon.EntityId) != 0:
                    batch.Add(new(0, "summon", SeatOf(summon), summon.EntityId));
                    break;
                case MinionDiedFact death when Visible(death.EntityId) != 0:
                    batch.Add(new(0, "card_death", SeatOf(death), death.EntityId));
                    break;
                case TurnStartedFact turn:
                    batch.Add(new(0, "turn_start", SeatOf(turn), Amount: turn.Turn));
                    break;
            }
        }
        if (after.State == State.COMPLETE) batch.Add(new(0, "game_over", winner ?? 0));
        return batch;
    }
}
