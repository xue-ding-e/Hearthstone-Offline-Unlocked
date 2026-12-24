using SabberStoneCore.Enums;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-classic-choices")]
    internal static void VerifyWildClassicChoices()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { RootsAndWisps, StarfallAndLore, DarkWispersAndRage, RavenIdolChoices })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void RootsAndWisps()
    {
        foreach (int branch in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "AT_037", "OG_195" },
                startingBoard: new[] { "CS2_142", "GILA_601", "CS2_182" }, p2Board: new[] { "GILA_601" }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            var roots = player.HandZone.Single(c => c.Card.Id == "AT_037");
            Check(roots.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "AT_037a", "AT_037b" }), "Roots has its two authored modes");
            GiveMana(player);
            var rootOptions = PlayOptions(roots).Where(option => option.ChooseOne == branch).ToArray();
            var rootChoice = rootOptions.Single(option => branch == 1 ? option.Target?.Id == enemy.Hero.Id : option.Target == null);
            Check(rootOptions.All(option => option.Target?.Card.Id != "GILA_601") && game.Process(rootChoice),
                "Roots resolves the requested target or the untargeted Sapling option");
            var saplings = player.BoardZone.Where(c => c.Card.Id == "AT_037t").ToArray();
            Check(saplings.Length == (branch == 1 ? 0 : 2) &&
                saplings.All(c => c.AttackDamage == 1 && c.Health == 1) && enemy.Hero.Damage == (branch == 1 ? 3 : 0),
                "Living Roots applies either spell-powered damage or the exact two Saplings");

            var wisps = player.HandZone.Single(c => c.Card.Id == "OG_195");
            Check(wisps.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "OG_195a", "OG_195b" }), "Wisps has its two authored modes");
            int free = player.BoardZone.FreeSpace;
            var yeti = player.BoardZone.Single(c => c.Card.Id == "CS2_182");
            GiveMana(player);
            Check(game.Process(PlayOptions(wisps).Single(option => option.ChooseOne == branch)), "Wisps accepts the selected branch");
            Check(branch == 1
                ? player.BoardZone.Count(c => c.Card.Id == "OG_195c" && c.AttackDamage == 1 && c.Health == 1) == free && yeti.Health == 5
                : !player.BoardZone.Any(c => c.Card.Id == "OG_195c") && yeti.AttackDamage == 6 && yeti.Health == 7 &&
                  HasAttachment(yeti, "OG_195e") && player.BoardZone.Single(c => c.Card.Id == "GILA_601").Health == 3,
                "Wisps either fills all remaining slots or buffs the ordinary allies");
        }
        Console.WriteLine("PASS M7 mechanic AT_037 AT_037a AT_037b AT_037t OG_195 OG_195a OG_195b OG_195c OG_195e: exact options, damage, hand-selected summons and ally buffs");
    }

    private static void StarfallAndLore()
    {
        foreach (int branch in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "NEW1_007", "NEW1_008" },
                startingBoard: new[] { "CS2_142", "GILA_601" }, p2Board: new[] { "CS2_200", "CS2_182", "GILA_601" }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            var ogre = enemy.BoardZone.First();
            var yeti = enemy.BoardZone[1];
            var starfall = player.HandZone.Single(c => c.Card.Id == "NEW1_007");
            var lore = player.HandZone.Single(c => c.Card.Id == "NEW1_008");
            Check(starfall.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "NEW1_007a", "NEW1_007b" }) &&
                lore.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "NEW1_008a", "NEW1_008b" }), "both cards expose the exact authored modes");
            GiveMana(player);
            Check(game.Process(PlayOptions(starfall).Single(option => option.ChooseOne == branch &&
                (branch == 1 ? option.Target == null : option.Target?.Id == ogre.Id))), "Starfall accepts the selected target or area branch");
            Check(branch == 1 ? ogre.Damage == 3 && yeti.Damage == 3
                : ogre.Damage == 6 && yeti.Damage == 0, "Starfall applies the exact Spell Damage-enhanced hit or sweep");
            player.Hero.Damage = 9;
            int deck = player.DeckZone.Count;
            GiveMana(player);
            Check(game.Process(PlayOptions(lore).First(option => option.ChooseOne == branch &&
                (branch == 1 ? option.Target == null : option.Target?.Id == player.Hero.Id))), "Lore accepts the selected target or draw branch");
            Check(branch == 1 ? player.DeckZone.Count == deck - 2 && player.Hero.Damage == 9
                : player.DeckZone.Count == deck && player.Hero.Damage == 2, "Ancient of Lore draws two or heals seven");
        }
        Console.WriteLine("PASS M7 mechanic NEW1_007 NEW1_007a NEW1_007b NEW1_008 NEW1_008a NEW1_008b: exact branches, single or area damage, two draws or seven healing");
    }

    private static void DarkWispersAndRage()
    {
        foreach (int branch in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "GVG_041", "OG_047" },
                startingBoard: new[] { "CS2_182" }, p2Board: new[] { "GILA_601", "CS2_200" }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            var yeti = player.BoardZone.Single();
            var whispers = player.HandZone.Single(c => c.Card.Id == "GVG_041");
            var rage = player.HandZone.Single(c => c.Card.Id == "OG_047");
            Check(whispers.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "GVG_041a", "GVG_041b" }) &&
                rage.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "OG_047a", "OG_047b" }), "both spells preserve their authored option IDs");
            GiveMana(player);
            Check(game.Process(PlayOptions(whispers).Single(option => option.ChooseOne == branch &&
                (branch == 1 ? option.Target?.Id == yeti.Id : option.Target == null))), "Dark Wispers accepts the selected branch");
            Check(branch == 1 ? yeti.AttackDamage == 9 && yeti.Health == 10 && yeti.HasTaunt && HasAttachment(yeti, "GVG_041c")
                : player.BoardZone.Count(c => c.Card.Id == "CS2_231") == 5 && yeti.AttackDamage == 4 && !yeti.HasTaunt,
                "Wispers chooses the exact +5/+5 Taunt attachment or five Wisps");
            GiveMana(player);
            Check(game.Process(PlayOptions(rage).Single(option => option.ChooseOne == branch)), "Feral Rage accepts the selected branch");
            Check(branch == 1 ? player.Hero.AttackDamage == 4 && player.Hero.Armor == 0 && HasAttachment(player.Hero, "OG_047e")
                : player.Hero.AttackDamage == 0 && player.Hero.Armor == 8, "Feral Rage grants the selected Attack or Armor");
            Check(game.Process(EndTurnTask.Any(player)) && player.Hero.AttackDamage == 0 &&
                (branch == 1 || player.Hero.Armor == 8) && game.CurrentPlayer == enemy, "the Attack expires and Armor remains");
        }
        Console.WriteLine("PASS M7 mechanic GVG_041 GVG_041a GVG_041b GVG_041c OG_047 OG_047a OG_047b OG_047e: exact summon, buff, Armor and temporary Attack branches");
    }

    private static void RavenIdolChoices()
    {
        foreach (int branch in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "LOE_115" }, wildPool: true);
            var player = game.Player1;
            var idol = player.HandZone.Single(c => c.Card.Id == "LOE_115");
            Check(idol.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "LOE_115a", "LOE_115b" }),
                "Raven Idol retains exact legacy branch IDs");
            GiveMana(player);
            Check(game.Process(PlayOptions(idol).Single(option => option.ChooseOne == branch)), "Raven Idol opens the selected Discover");
            var candidates = player.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
            var requested = branch == 1 ? CardType.MINION : CardType.SPELL;
            Check(candidates.Length == 3 && candidates.All(c => c.Card.Type == requested) &&
                candidates.Select(c => c.Card.Id).Distinct().Count() == 3, "the inner options are distinct and have the selected type");
            Check(game.Process(ChooseTask.Pick(player, candidates[0].Id)) && player.Choice == null &&
                player.HandZone.Any(c => c.Card.Id == candidates[0].Card.Id), "selecting the inner offer grants the exact definition");
        }
        Console.WriteLine("PASS M7 mechanic LOE_115 LOE_115a LOE_115b: exact outer IDs and nested minion or spell offers");
    }
}
