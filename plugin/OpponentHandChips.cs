#if ENGINE_SOURCE
using System.Collections.Generic;
using System.Linq;

internal static class OpponentHandChips
{
    // The opponent's hand. The full history says when and how each card came (its entry, matched by sequence); the fair view says
    // which source the player saw. Nothing shows before the mulligan is over: until then no card is settled as kept or replaced.
    internal static void Collect(SabberStoneCore.Model.Game game, NativeMatch match, Dictionary<int, Chip> found)
    {
        var facts = game.HistoryFacts;
        var firstTurn = facts.Query.Events<SabberStoneCore.Model.TurnStartedFact>().FirstOrDefault();
        if (firstTurn == null) return;
        var them = game.Player2;
        var fair = facts.ProjectForFairView(game, game.Player1.PlayerId);
        var fairEntries = new Dictionary<long, SabberStoneCore.Model.HandEnteredFact>();
        foreach (var entry in fair.Query.HandEntries()) fairEntries[entry.Sequence] = entry;
        var entries = new Dictionary<int, SabberStoneCore.Model.HandEnteredFact>();
        foreach (var entry in facts.Query.HandEntries()) if (entry.ControllerId == them.Id) entries[entry.EntityId] = entry;
        // A public play or board transform keeps its definition after a bounce. The fair
        // projection redacts its entity id; join by sequence, never by a hidden hand definition.
        var publicForms = new Dictionary<long, int>();
        foreach (var fact in fair.Records)
        {
            if (fact is SabberStoneCore.Model.HistoryCardFact card && card.DefinitionKnown) publicForms[fact.Sequence] = card.DbfId;
            else if (fact is SabberStoneCore.Model.MinionFormChangedFact form) publicForms[fact.Sequence] = form.NewDefinition.DbfId;
        }
        var known = new Dictionary<int, string>();
        foreach (var fact in facts.Records)
        {
            if (!publicForms.TryGetValue(fact.Sequence, out int dbf)) continue;
            int entity = fact is SabberStoneCore.Model.HistoryCardFact card ? card.EntityId : ((SabberStoneCore.Model.MinionFormChangedFact)fact).NewEntityId;
            if (entries.TryGetValue(entity, out var arrival) && fact.Sequence < arrival.Sequence)
                known[entity] = SabberStoneCore.Model.Cards.FromAssetId(dbf)?.Name;
        }

        foreach (var card in them.HandZone)
        {
            entries.TryGetValue(card.Id, out var entry);
            // Read only the Temporary/Ghostly marker native transport exposed to the human client.
            var hand = new HandFacts { Temporary = match.IsVisibleTemporary(card.Id) };
            if (entry == null || entry.Sequence < firstTurn.Sequence)
            {
                hand.Turn = 0;
                if (match.IsOpponentCoin(card.Id)) hand.Origin = HandOrigin.Coin;
                else if (entry != null && entry.EntryKind == SabberStoneCore.Model.HistoryHandEntryKind.Generated) hand.Origin = HandOrigin.Created;
                else hand.Origin = match.OpponentDealt(card.Id) ? HandOrigin.Kept : HandOrigin.Mulligan;
            }
            else
            {
                hand.Turn = entry.Turn;
                fairEntries.TryGetValue(entry.Sequence, out var fairEntry);
                hand.Source = Name(game, fairEntry?.SourceId ?? 0, card.Id);
                var from = entry.FromZone;
                if (from == SabberStoneCore.Enums.Zone.PLAY || from == SabberStoneCore.Enums.Zone.GRAVEYARD)
                {
                    hand.Origin = HandOrigin.Returned;
                    known.TryGetValue(card.Id, out hand.Known);
                }
                else if (from == SabberStoneCore.Enums.Zone.DECK || entry.EntryKind == SabberStoneCore.Model.HistoryHandEntryKind.Draw
                    || entry.EntryKind == SabberStoneCore.Model.HistoryHandEntryKind.TurnStartDraw)
                {
                    hand.Origin = HandOrigin.Drawn;
                    // The draw at the start of a turn has no card behind it.
                    if (entry.EntryKind == SabberStoneCore.Model.HistoryHandEntryKind.TurnStartDraw) hand.Source = null;
                }
                else if (entry.EntryKind == SabberStoneCore.Model.HistoryHandEntryKind.Generated) hand.Origin = HandOrigin.Created;
                else hand.Origin = HandOrigin.Other;
            }
            var chip = CardChips.Hand(hand);
            if (chip != null) found[match.WireReturnId(card.Id)] = chip;
        }
    }

    // A source's name when the fair view kept it (it is not hidden) and it is a card: not a player or the game, not the card itself.
    private static string Name(SabberStoneCore.Model.Game game, int id, int self)
    {
        if (id == 0 || id == self || !game.IdEntityDic.TryGetValue(id, out var entity)) return null;
        return entity is SabberStoneCore.Model.Entities.IPlayable playable ? playable.Card?.Name : null;
    }
}
#endif
