using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-mana")]
    internal static void VerifyWildMana()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { AvianaTurns, KunChoices, ForbiddenMana, LivingManaCrystals })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void AvianaTurns()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "GIL_800" },
            p1Hand: new[] { "CS2_029", "CS2_182" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var fireball = player.HandZone.Single(card => card.Card.Id == "CS2_029");
        var yeti = player.HandZone.First(card => card.Card.Id == "CS2_182");
        var enemySpell = PlayToHand(enemy, "CS2_029");
        game.AuraUpdate();
        Check(fireball.Cost == 0 && yeti.Cost == 0 && enemySpell.Cost == 4, "Aviana offers every eligible first play to the active player");
        UseHeroPower(game, player);
        Check(fireball.Cost == 0 && yeti.Cost == 0, "a Hero Power leaves Aviana idle");
        PlayCard(game, player, fireball, enemy.Hero);
        Check(fireball.Zone == player.GraveyardZone && yeti.Cost == 4 && enemySpell.Cost == 4, "the first card play consumes the active discount");
        Check(game.Process(EndTurnTask.Any(player)) && enemySpell.Cost == 0 && yeti.Cost == 4,
            "the free first card shifts to the opponent when its turn starts");
        Check(game.Process(EndTurnTask.Any(enemy)) && enemySpell.Cost == 4 && yeti.Cost == 0,
            "Aviana resets for the next turn");
        player.BoardZone.Single(card => card.Card.Id == "GIL_800").Silence();
        game.AuraUpdate();
        Check(yeti.Cost == 4, "Silence removes the active free-play aura");
        Console.WriteLine("PASS M7 mechanic GIL_800 GIL_800e2: first play each turn, both players, Hero Power control, and Silence");
    }

    private static void KunChoices()
    {
        foreach (int branch in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "CFM_308", "CFM_630" }, wildPool: true);
            var player = game.Player1;
            GiveMana(player, 9);
            var coin = player.HandZone.Single(card => card.Card.Id == "CFM_630");
            Check(game.Process(PlayOptions(coin).Single()) && player.BaseMana == 9 && player.RemainingMana == 10,
                "Counterfeit Coin grants one temporary mana without adding a permanent crystal");
            var kun = player.HandZone.Single(card => card.Card.Id == "CFM_308");
            Check(kun.ChooseOnePlayables.Select(card => card.Card.Id).SequenceEqual(new[] { "CFM_308a", "CFM_308b" }),
                "Kun offers the two authored branches");
            Check(game.Process(PlayOptions(kun).First(option => option.ChooseOne == branch)), "Kun accepts the selected branch");
            Check(player.BaseMana == 9 &&
                (branch == 1 ? player.Hero.Armor == 10 && player.RemainingMana == 0
                    : player.Hero.Armor == 0 && player.RemainingMana == 9),
                "Kun grants only the chosen Armor or refresh, and spent temporary mana stays spent");
        }
        Console.WriteLine("PASS M7 mechanic CFM_308 CFM_308a CFM_308b CFM_630: temporary mana, exact Kun options, Armor or refreshed crystals");
    }

    private static void ForbiddenMana()
    {
        foreach (string id in new[] { "OG_051", "OG_114", "OG_198" })
        foreach (int mana in new[] { 0, 3 })
        {
            var game = HeroFight("GILA_900h", startingBoard: Enumerable.Repeat("CS2_182", 6).ToArray(),
                p1Hand: new[] { id }, wildPool: true);
            var player = game.Player1;
            var source = player.HandZone.Single(card => card.Card.Id == id);
            GiveMana(player, 5);
            player.UsedMana = 5 - mana - source.Cost;
            player.Hero.Damage = 10;
            var option = PlayOptions(source).First(play => id != "OG_198" || play.Target?.Id == player.Hero.Id);
            Check(game.Process(option) && player.RemainingMana == 0 && player.BaseMana == 5,
                id + " spends the available mana without deleting crystals");
            switch (id)
            {
                case "OG_051":
                    var minion = (Minion)source;
                    Check(minion.AttackDamage == 1 + mana && minion.Health == 1 + mana &&
                        (mana == 0 || HasAttachment(minion, "OG_051e")), "Ancient scales both stats with the actual spend");
                    break;
                case "OG_114":
                    var tentacles = player.BoardZone.Where(minion => minion.Card.Id == "OG_114a").ToArray();
                    Check(tentacles.Length == Math.Min(mana, 1) &&
                        tentacles.All(minion => minion.AttackDamage == 1 && minion.Health == 1),
                        "Ritual respects the one free board slot and summons its exact token");
                    break;
                default:
                    Check(player.Hero.Damage == 10 - 2 * mana, "Healing restores twice the mana spent");
                    break;
            }
        }
        Console.WriteLine("PASS M7 mechanic OG_051 OG_051e OG_114 OG_114a OG_198: zero and positive spends, stat scaling, full slot cap, and doubled Heal");
    }

    private static void LivingManaCrystals()
    {
        foreach (int slots in new[] { 0, 2 })
        {
            var game = HeroFight("GILA_900h", startingBoard: Enumerable.Repeat("CS2_182", 7 - slots).ToArray(),
                p1Hand: new[] { "UNG_111" }, wildPool: true);
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "UNG_111"));
            var roots = player.BoardZone.Where(minion => minion.Card.Id == "UNG_111t1").ToArray();
            Check(roots.Length == slots && roots.All(minion => minion.AttackDamage == 2 && minion.Health == 2) &&
                player.BaseMana == 10 - slots, "Living Mana transforms only as many crystals as free board slots");
            if (slots == 0) continue;
            roots[0].Silence();
            foreach (var root in roots) root.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Check(player.BaseMana == 9, "only the unsilenced root restores a crystal");
        }
        Console.WriteLine("PASS M7 mechanic UNG_111 UNG_111t1: board capacity, exact tokens, crystal conversion and unsilenced death recovery");
    }
}
