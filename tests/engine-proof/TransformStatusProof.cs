using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class TransformStatusProof
{
    [GroupProof("transform-status")]
    internal static void Run()
    {
        foreach (bool history in new[] { true, false })
        {
            var filler = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
            var g = new Game(new GameConfig { StartPlayer = 1, Shuffle = false, SkipMulligan = true,
                History = history, Player1Deck = filler, Player2Deck = filler });
            g.StartGame();
            var player = g.CurrentPlayer;
            Summon(player, "CS2_231");
            var minion = Summon(player, "CS2_182");
            var reset = new[] {
                GameTag.FROZEN, GameTag.SILENCED, GameTag.IMMUNE, GameTag.STEALTH, GameTag.TAUNT,
                GameTag.DIVINE_SHIELD, GameTag.WINDFURY, GameTag.POISONOUS, GameTag.LIFESTEAL,
                GameTag.REBORN, GameTag.HAS_BEEN_REBORN, GameTag.CANT_ATTACK, GameTag.CHARGE, GameTag.RUSH,
                GameTag.CANT_BE_TARGETED_BY_SPELLS, GameTag.CANT_BE_TARGETED_BY_HERO_POWERS,
                GameTag.SPELLPOWER, GameTag.DAMAGE, GameTag.NUM_ATTACKS_THIS_TURN
            };
            foreach (var tag in reset) minion[tag] = 1;
            minion.NumAttacksThisTurn = 1;
            minion.IsExhausted = false;
            int position = minion.ZonePosition;
            var result = Generic.ChangeEntityBlock(player, minion, Cards.FromId("CS2_231"), true);
            Core2026Proof.Check(result == minion && minion.Card.Id == "CS2_231" && minion.Controller == player
                && minion.Zone == player.BoardZone && minion.ZonePosition == position, "#726 transform keeps board actor and slot");
            foreach (var tag in reset)
                Core2026Proof.Check(minion[tag] == 0, "#726 engine resets " + tag);
            Core2026Proof.Check(!minion.IsFrozen && !minion.IsSilenced && !minion.HasCharge && !minion.IsRush && !minion.CantAttack
                && minion.IsExhausted && minion.Health == minion.BaseHealth, "#726 ordinary new form has summoning sickness and full health");
            if (history)
            {
                var change = g.PowerHistory.Full.OfType<PowerHistoryChangeEntity>().Single(e => e.Entity.Id == minion.Id);
                foreach (var tag in reset)
                    Core2026Proof.Check(change.Entity.Tags.TryGetValue(tag, out int value) && value == 0, "#726 CHANGE_ENTITY resets " + tag);
            }

            var charge = Cards.FromId("CS2_124");
            minion.IsFrozen = true;
            Generic.ChangeEntityBlock(player, minion, charge, false);
            Core2026Proof.Check(minion.IsFrozen && !minion.CanAttack, "#726 retained-enchantment change keeps Freeze");
            minion.HasCharge = false;
            Generic.ChangeEntityBlock(player, minion, charge, true);
            Core2026Proof.Check(!minion.IsFrozen && minion.HasCharge && minion.CanAttack, "#726 fresh printed Charge can attack immediately after thawing");
        }
        Console.WriteLine("PASS #726 transform status");
    }
}
