using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.CardSets.Client.Sets;
using NativeHistory = PegasusGame.PowerHistory;
using NativeMeta = PegasusGame.PowerHistoryMetaData;

namespace TransportInvariants;
using Zone = SabberStoneCore.Enums.Zone;

internal sealed partial class HistoryShape
{
    // Bulwark absorbs a hit on its equipped hero by losing one durability. TARGET names the
    // hero while DAMAGE and the immediately following durability mutation name the weapon.
    private int EffectTarget(Block block, int victim, NativeMeta meta, int rowIndex, NativeHistory packet)
    {
        if (block == null || meta.Type != HistoryMeta.Type.DAMAGE || meta.Data != 1 || meta.Info.Count != 1 ||
            (int)block.Start.Type != (int)BlockType.POWER || Type(victim) != (int)CardType.WEAPON ||
            HasTarget(block, victim)) return victim;
        var weapon = Entity(victim);
        if (weapon.Get(GameTag.ZONE) != (int)Zone.PLAY || weapon.Get(GameTag.SILENCED) != 0 ||
            !Cards.TryFromId(weapon.CardId, out var card) || card[SabberStoneCore.Actions.CombatRules.ReplaceHeroDamage] == 0)
            return victim;
        int next = rowIndex + 1;
        if (next >= packet.List.Count || packet.List[next].TagChange is not { } tag ||
            tag.Entity != victim || tag.Tag != (int)GameTag.DAMAGE || tag.Value != weapon.Get(GameTag.DAMAGE) + 1)
            return victim;
        foreach (int candidate in block.Targets)
        {
            var hero = Entity(candidate);
            if (Type(candidate) == (int)CardType.HERO && hero.Get(GameTag.ZONE) == (int)Zone.PLAY &&
                hero.Get(GameTag.WEAPON) == victim && hero.Get(GameTag.CONTROLLER) == weapon.Get(GameTag.CONTROLLER))
                return candidate;
        }
        return victim;
    }

    // A played replacement hero inherits the departing hero's fatigue counter. A new fatigue
    // tick still needs a dedicated block. Check the old counter and the actual player handover.
    private bool InheritsFatigue(Block block, int incoming, int before, int value, int rowIndex, NativeHistory packet)
    {
        if (block == null || (int)block.Start.Type != (int)BlockType.PLAY || block.Start.Source != incoming ||
            before != 0 || value <= 0 || Type(incoming) != (int)CardType.HERO ||
            Entity(incoming).Get(GameTag.ZONE) != (int)Zone.PLAY) return false;
        var owner = Entity(incoming).Get(GameTag.CONTROLLER);
        int retired = 0, nested = 0;
        for (int at = rowIndex + 1; at < packet.List.Count; at++)
        {
            var entry = packet.List[at];
            // The friendly power slot is retired in a nested trigger before HERO_ENTITY changes.
            if (entry.HasPowerStart) { nested++; continue; }
            if (entry.HasPowerEnd) { if (nested == 0) break; nested--; continue; }
            if (nested != 0 || entry.TagChange is not { } tag) continue;
            if (tag.Tag == (int)GameTag.ZONE && tag.Value == (int)Zone.SETASIDE && tag.Entity != incoming &&
                Type(tag.Entity) == (int)CardType.HERO && Entity(tag.Entity).Get(GameTag.ZONE) == (int)Zone.PLAY &&
                Entity(tag.Entity).Get(GameTag.CONTROLLER) == owner && Entity(tag.Entity).Get(GameTag.FATIGUE) == value)
                retired = tag.Entity;
            if (tag.Tag == (int)GameTag.HERO_ENTITY)
                return retired != 0 && tag.Value == incoming && Entity(tag.Entity).Get(GameTag.HERO_ENTITY) == retired;
        }
        return false;
    }

    // For hand forms, a CHANGE_ENTITY first restores printed stats. Only a pre-existing,
    // unchanged set of enchantments may account for a later exact restoration of the same layer.
    private sealed record HeldForm(string Id, int Owner, int[] Attachments);
    private readonly Dictionary<int, HeldForm> heldForms = new();
    private int[] EnchantmentsOn(int id) => entities.Where(pair => pair.Value.Get(GameTag.ATTACHED) == id &&
        pair.Value.Get(GameTag.ZONE) == (int)Zone.PLAY && pair.Value.Get(GameTag.CARDTYPE) == (int)CardType.ENCHANTMENT &&
        !string.IsNullOrEmpty(pair.Value.CardId)).Select(pair => pair.Key).Order().ToArray();

    private void TrackHeldForm(int id, ClientEntity previous, string next)
    {
        heldForms.Remove(id);
        if (previous.CardId == "CATA_615" && next == "CATA_615t" ||
            previous.CardId.StartsWith("BE_781", StringComparison.Ordinal) && next?.StartsWith("BE_781t", StringComparison.Ordinal) == true)
        {
            var attached = EnchantmentsOn(id);
            if (attached.Length > 0) heldForms[id] = new(next, previous.Get(GameTag.CONTROLLER), attached);
        }
    }

    private bool RestoresHeldLayer(int id, ClientEntity entity, GameTag stat, int value)
    {
        if (!heldForms.TryGetValue(id, out var form) || form.Id != entity.CardId ||
            entity.Get(GameTag.CONTROLLER) != form.Owner || !retainedHandLayers.TryGetValue(id, out var layer) ||
            layer.Scope == null || layer.Scope != blocks.LastOrDefault() || !form.Attachments.SequenceEqual(EnchantmentsOn(id)))
            return false;
        var printed = Cards.FromId(form.Id);
        int basis = stat == GameTag.ATK ? printed.ATK : printed.Health;
        int delta = stat == GameTag.ATK ? layer.Attack : layer.Health;
        return delta > 0 && entity.Get(stat) == basis && value == (long)basis + delta;
    }

    // Scorching Winds has a second, separately animated impact only after a Fire spell leaves
    // its owner's hand. The engine proof checks two impacts and the intervening discard.
    private void ObserveDiscard(int id, ClientEntity entity)
    {
        var parent = Current;
        if (parent?.Card != "FIR_910" || parent.AimedImpacts != 1 ||
            entity.Get(GameTag.CONTROLLER) != Entity(parent.Start.Source).Get(GameTag.CONTROLLER) ||
            game == null || !game.IdEntityDic.TryGetValue(engineId(id), out var discarded) ||
            discarded.Card.Id != entity.CardId || !ScorchingWinds.IsFireSpell(discarded)) return;
        parent.FireDiscards++;
    }

    private static bool IsDiscardRepeat(Block child, string variant, bool same, Block[] peers) =>
        variant == "nested-in-POWER" && same && child.Card == "FIR_910" &&
        child.Start.Target > 0 && child.Start.HasEffectIndex && child.Start.EffectIndex == 0 &&
        child.AimedImpacts == 1 && child.HitMeta == 3 && peers.Length == 1 &&
        peers[0] is { Card: "FIR_910", AimedImpacts: 1, FireDiscards: 1, HitMeta: 3 } parent &&
        parent.Start.Source == child.Start.Source && parent.Start.Target == child.Start.Target &&
        parent.EffectChildren.Count(b => b.Start.Source == child.Start.Source) == 1;
}
