using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// A dragged weapon predicts HAND -> ZoneWeapon at position 0 (InputManager.DropHeldMinionLikeCard ->
// ZoneMgr.AddPredictedLocalZoneChange(..., 0, 0)). ZoneMgr.FindLocalChangeListMatchingServerChangeList only pairs
// that prediction with the PLAY block's own task list if ZONE_POSITION=0 follows ZONE=PLAY before any nested
// block (such as a Battlecry POWER block) or another entity's zone change (such as a replaced weapon moving to
// GRAVEYARD). Before PlayWeapon cleared ZonePosition immediately, Battlecry weapons like Purifier's Maul
// (LOOT_286t4) left their hand slot until FinishWeaponPlay -> Hero.AddWeapon, so the unmatched PLAY list
// bounced the weapon back to hand via SHOW_ENTITY and replayed the equip animation a second time.
internal static class WeaponEquipHistoryProof
{
    internal static void Run()
    {
        var failures = new List<string>();
        foreach (var proof in new (string Name, Action Run)[] {
            ("Purifier's Maul from hand slot 1, no existing weapon", () => PurifiersMaul(handSize: 1, slot: 0, existingWeapon: null)),
            ("Purifier's Maul from hand slot 3, no existing weapon", () => PurifiersMaul(handSize: 4, slot: 2, existingWeapon: null)),
            ("Purifier's Maul replacing an existing weapon", () => PurifiersMaul(handSize: 3, slot: 1, existingWeapon: "CS2_106")),
            ("Fiery War Axe replacing Twig of the World Tree", AxeOverTwig),
            ("Perdition's Blade Combo", PerditionsBladeCombo),
        })
        {
            try { proof.Run(); Console.WriteLine("PASS weapon equip history: " + proof.Name); }
            catch (Exception error) { failures.Add(proof.Name + ": " + error.Message); Console.WriteLine("FAIL " + failures[^1]); }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
    }

    private static Game Fixture(CardClass heroClass = CardClass.PALADIN)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = 11, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = heroClass, Player2HeroClass = CardClass.MAGE, History = true, Logging = false,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            FormatType = FormatType.FT_WILD
        });
        game.StartGame();
        var owner = game.Player1;
        while (owner.HandZone.Count > 0) owner.SetasideZone.Add(owner.HandZone.Remove(owner.HandZone[0]));
        owner.BaseMana = 10;
        owner.UsedMana = 0;
        return game;
    }

    private static Weapon AddWeaponAtSlot(Controller owner, string cardId, int handSize, int slot)
    {
        Weapon weapon = null;
        for (int i = 0; i < handSize; i++)
        {
            var card = Entity.FromCard(owner, Cards.FromId(i == slot ? cardId : "CS2_182"), zone: owner.HandZone);
            if (i == slot) weapon = (Weapon)card;
        }
        Check(weapon != null && weapon[GameTag.ZONE_POSITION] == slot + 1,
            $"weapon starts in hand at 1-based slot {slot + 1}");
        return weapon;
    }

    // Verifies the PLAY block's own pre-child task list emits exactly one ZONE=PLAY for the weapon,
    // immediately paired with ZONE_POSITION=0 (no intervening zone move or other entity's position change),
    // and never repeats ZONE=PLAY or ZONE_POSITION for that weapon later in the block.
    private static List<IPowerHistoryEntry> VerifySinglePairedWeaponEquip(List<IPowerHistoryEntry> entries, Weapon weapon, string label)
    {
        int playStart = entries.FindIndex(e => e is PowerHistoryBlockStart s && s.BlockType == BlockType.PLAY && s.Source == weapon.Id);
        Check(playStart >= 0, label + ": PLAY block starts for weapon");
        int depth = 0, playEnd = -1;
        for (int i = playStart; i < entries.Count; i++)
        {
            if (entries[i] is PowerHistoryBlockStart) depth++;
            else if (entries[i] is PowerHistoryBlockEnd && --depth == 0) { playEnd = i; break; }
        }
        Check(playEnd > playStart, label + ": PLAY block closes");
        var block = entries.GetRange(playStart, playEnd - playStart + 1);

        var zoneToPlay = new List<int>();
        var posChanges = new List<int>();
        int firstNested = -1;
        depth = 0;
        for (int i = 0; i < block.Count; i++)
        {
            var entry = block[i];
            if (entry is PowerHistoryBlockStart)
            {
                if (depth == 1 && firstNested < 0) firstNested = i;
                depth++;
                continue;
            }
            if (entry is PowerHistoryBlockEnd) { depth--; continue; }
            if (entry is PowerHistoryTagChange tc && tc.EntityId == weapon.Id)
            {
                if (tc.Tag == GameTag.ZONE && tc.Value == (int)Zone.PLAY) zoneToPlay.Add(i);
                if (tc.Tag == GameTag.ZONE_POSITION) posChanges.Add(i);
            }
        }

        Check(zoneToPlay.Count == 1, $"{label}: expected exactly 1 ZONE=PLAY tag change, got {zoneToPlay.Count}");
        Check(posChanges.Count == 1, $"{label}: expected exactly 1 ZONE_POSITION tag change, got {posChanges.Count}");
        int enter = zoneToPlay[0], clear = posChanges[0];
        Check(clear == enter + 1, $"{label}: ZONE_POSITION=0 must immediately follow ZONE=PLAY (enter={enter}, clear={clear})");
        Check(((PowerHistoryTagChange)block[clear]).Value == 0, label + ": ZONE_POSITION clears to 0");
        Check(firstNested < 0 || clear < firstNested,
            $"{label}: ZONE_POSITION=0 must precede the first nested block (clear={clear}, nested={firstNested})");
        Check(weapon[GameTag.ZONE] == (int)Zone.PLAY && weapon[GameTag.ZONE_POSITION] == 0,
            label + ": engine weapon tags agree (ZONE=PLAY, ZONE_POSITION=0)");
        return block;
    }

    private static void PurifiersMaul(int handSize, int slot, string existingWeapon)
    {
        var game = Fixture(CardClass.PALADIN);
        var owner = game.Player1;
        var recruitA = (Minion)Entity.FromCard(owner, Cards.FromId("CS2_101t"), zone: owner.BoardZone);
        var recruitB = (Minion)Entity.FromCard(owner, Cards.FromId("CS2_101t"), zone: owner.BoardZone);
        Weapon oldWeapon = null;
        if (existingWeapon != null)
        {
            oldWeapon = (Weapon)Entity.FromCard(owner, Cards.FromId(existingWeapon));
            owner.Hero.AddWeapon(oldWeapon);
        }
        var maul = AddWeaponAtSlot(owner, "LOOT_286t4", handSize, slot);
        int cursor = game.PowerHistory.Full.Count;

        Check(game.Process(PlayCardTask.Any(owner, maul)), "play Purifier's Maul");
        var delta = game.PowerHistory.Full.Skip(cursor).ToList();
        var block = VerifySinglePairedWeaponEquip(delta, maul, $"LOOT_286t4 hand={handSize} slot={slot} replace={existingWeapon ?? "none"}");

        int powerStart = block.FindIndex(e => e is PowerHistoryBlockStart s && s.BlockType == BlockType.POWER && s.Source == maul.Id);
        Check(powerStart > 0, "Purifier's Maul opens a Battlecry POWER block");
        Check(recruitA.HasDivineShield && recruitB.HasDivineShield, "Purifier's Maul Battlecry gives friendly minions Divine Shield");
        Check(owner.Hero.Weapon == maul, "Purifier's Maul is equipped");
        if (oldWeapon != null)
            Check(oldWeapon.Zone == owner.GraveyardZone, "replaced weapon moved to graveyard");
    }

    private static void AxeOverTwig()
    {
        var game = Fixture(CardClass.DRUID);
        var owner = game.Player1;
        var twig = (Weapon)Entity.FromCard(owner, Cards.FromId("LOOT_392"), zone: owner.HandZone);
        Check(game.Process(PlayCardTask.Any(owner, twig)), "play Twig");
        owner.UsedMana = 7;
        var axe = AddWeaponAtSlot(owner, "CS2_106", handSize: 2, slot: 1);
        int cursor = game.PowerHistory.Full.Count;

        Check(game.Process(PlayCardTask.Any(owner, axe)), "play Fiery War Axe over Twig");
        var delta = game.PowerHistory.Full.Skip(cursor).ToList();
        var block = VerifySinglePairedWeaponEquip(delta, axe, "Axe over Twig");

        int clear = block.FindIndex(e => e is PowerHistoryTagChange tc && tc.EntityId == axe.Id && tc.Tag == GameTag.ZONE_POSITION && tc.Value == 0);
        int oldLeaves = block.FindIndex(e => e is PowerHistoryTagChange tc && tc.EntityId == twig.Id && tc.Tag == GameTag.ZONE && tc.Value == (int)Zone.GRAVEYARD);
        Check(oldLeaves > clear, "new weapon clears ZONE_POSITION before replaced weapon leaves to graveyard");
        Check(owner.Hero.Weapon == axe && twig.Zone == owner.GraveyardZone, "Axe replaces Twig");
        Check(owner.UsedMana == 0, "Twig Deathrattle still refreshes Mana Crystals");
    }

    private static void PerditionsBladeCombo()
    {
        var game = Fixture(CardClass.ROGUE);
        var owner = game.Player1;
        var enemy = (Minion)Entity.FromCard(owner.Opponent, Cards.FromId("CS2_182"), zone: owner.Opponent.BoardZone);
        var coin = Entity.FromCard(owner, Cards.FromId("GAME_005"), zone: owner.HandZone);
        Check(game.Process(PlayCardTask.Any(owner, coin)), "play Coin to activate Combo");
        var blade = AddWeaponAtSlot(owner, "EX1_133", handSize: 3, slot: 2);
        int cursor = game.PowerHistory.Full.Count;

        Check(game.Process(PlayCardTask.Any(owner, blade, enemy)), "play Perdition's Blade with Combo");
        var delta = game.PowerHistory.Full.Skip(cursor).ToList();
        VerifySinglePairedWeaponEquip(delta, blade, "Perdition's Blade Combo");
        Check(owner.Hero.Weapon == blade && enemy.Damage == 2, "Perdition's Blade Combo deals 2 damage and equips");
    }

    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
