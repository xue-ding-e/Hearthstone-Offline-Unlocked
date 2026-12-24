using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-jades")]
    internal static void VerifyWildJades()
    {
        var game = HeroFight("GILA_500h3");
        var tess = game.Player1;
        var definitions = new List<string>();
        for (int summon = 1; summon <= 31; summon++)
        {
            var spirit = PlayToHand(tess, "CFM_715");
            PlayCard(game, tess, spirit);
            int size = Math.Min(30, summon);
            var golem = tess.BoardZone.Single(m => m.Id != spirit.Id);
            Check(golem.Card.Id == $"CFM_712_t{size:00}" && golem.AttackDamage == size && golem.Health == size &&
                golem.Cost == Math.Min(10, size) && golem.Card.Implemented && tess.JadeGolem == summon,
                $"Jade summon {summon} uses the right identity, base stats and capped printed cost");
            definitions.Add(golem.Card.Id);
            KillDeathrattleSubject(game, golem);
            KillDeathrattleSubject(game, tess.BoardZone.Single());
        }
        Check(game.Process(EndTurnTask.Any(tess)), "pass to the opposing side");
        var enemy = tess.Opponent;
        PlayCard(game, enemy, PlayToHand(enemy, "CFM_715"));
        Check(enemy.BoardZone.Any(m => m.Card.Id == "CFM_712_t01") && enemy.JadeGolem == 1 && tess.JadeGolem == 31,
            "each controller owns an independent Jade counter");
        Console.WriteLine($"PASS M7 mechanic CFM_715 {string.Join(" ", definitions.Distinct())}: all 30 fixed Jade forms, printed cost cap, and owner-specific counters");

        var combo = HeroFight("GILA_500h3", startingBoard: new[] { "CS2_142" }.Concat(Enumerable.Repeat("GILA_601", 5)).ToArray());
        tess = combo.Player1;
        PlayCard(combo, tess, PlayToHand(tess, "CFM_690"), tess.Opponent.Hero);
        Check(tess.Opponent.Hero.Damage == 4 && tess.JadeGolem == 0, "inactive Combo deals damage with Spell Damage and creates no Jade");
        var filler = PlayToHand(tess, "CS2_182");
        PlayCard(combo, tess, filler);
        PlayCard(combo, tess, PlayToHand(tess, "CFM_690"), tess.Opponent.Hero);
        Check(tess.Opponent.Hero.Damage == 8 && tess.BoardZone.IsFull &&
            tess.BoardZone.All(m => m.Card.Id != "CFM_712_t01") && tess.JadeGolem == 1,
            "an active Combo at full board advances Jade size even though the actor cannot enter");
        KillDeathrattleSubject(combo, tess.BoardZone.Single(m => m.Id == filler.Id));
        PlayCard(combo, tess, PlayToHand(tess, "CFM_690"), tess.Opponent.Hero);
        Check(tess.Opponent.Hero.Damage == 12 && tess.BoardZone.Single(m => m.Card.Id == "CFM_712_t02").Health == 2,
            "the next successful Combo uses the larger Jade");
        Console.WriteLine("PASS M7 mechanic CFM_690: inactive Combo, Spell Damage, full-board summon failure and the next Jade");

        var signet = HeroFight("GILA_500h3", loadout: new[] { "GILA_415" });
        tess = signet.Player1;
        var aya = PlayToHand(tess, "CFM_902");
        PlayCard(signet, tess, aya);
        Check(tess.BoardZone.Where(m => m.Id != aya.Id).OrderBy(m => m.OrderOfPlay).Select(m => m.Card.Id)
            .SequenceEqual(new[] { "CFM_712_t01", "CFM_712_t02" }),
            "Aya's Battlecry then Lunar Signet's Deathrattle create two distinct Jades");
        KillDeathrattleSubject(signet, tess.BoardZone.Single(m => m.Id == aya.Id));
        Check(tess.BoardZone.Any(m => m.Card.Id == "CFM_712_t03"), "Aya's natural Deathrattle advances the same counter");
        var swarmer = PlayToHand(tess, "CFM_691");
        PlayCard(signet, tess, swarmer);
        var stealth = tess.BoardZone.Single(m => m.Id == swarmer.Id);
        Check(stealth.HasStealth && tess.BoardZone.Any(m => m.Card.Id == "CFM_712_t04"), "Swarmer keeps Stealth and triggers once through Signet");
        stealth.Silence();
        KillDeathrattleSubject(signet, stealth);
        Check(tess.JadeGolem == 4 && tess.BoardZone.All(m => m.Card.Id != "CFM_712_t05"),
            "Silencing the Swarmer prevents any further Jade at death");
        var restored = Game.LoadSnapshot(signet.SaveSnapshot());
        PlayCard(restored, restored.Player1, PlayToHand(restored.Player1, "CFM_715"));
        Check(restored.Player1.BoardZone.Any(m => m.Card.Id == "CFM_712_t05"), "snapshot restore retains the shared Jade counter");
        Console.WriteLine("PASS M7 mechanic CFM_691 CFM_902: Signet order, natural Deathrattle, Silence and snapshot continuity");
    }
}
