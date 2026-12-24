using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-turn-triggers")]
    internal static void VerifyWildTurnTriggers()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { BonfireElemental, Duskbat, PlayAndDrawObservers, DeathListeners, TurnEndGifts, CobaltScalebane })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void BonfireElemental()
    {
        foreach (var (played, previous) in new[] { (true, false), (false, true), (true, true) })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "GIL_645", "UNG_809" });
            var player = game.Player1;
            var fireFly = player.HandZone.Single(c => c.Card.Id == "UNG_809");
            if (played)
            {
                PlayCard(game, player, fireFly);
                var flame = player.HandZone.Single(c => c.Card.Id == "UNG_809t1");
                Check(flame is Minion && flame.Card.IsRace(Race.ELEMENTAL) && flame.Card.ATK == 1 && flame.Card.Health == 2,
                    "Fire Fly places the exact 1/2 Elemental in hand");
            }
            else PutOnBoard(player, "UNG_809");
            if (previous) Check(game.Process(EndTurnTask.Any(player)) && game.Process(EndTurnTask.Any(player.Opponent)), "start the next friendly turn");
            int before = player.DeckZone.Count;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_645"));
            Check(player.DeckZone.Count == before - (played && previous ? 1 : 0), "Bonfire requires a played Elemental on the previous friendly turn");
        }
        Console.WriteLine("PASS M7 mechanic UNG_809 UNG_809t1 GIL_645: Fire Fly creates the exact token and only a previous-turn Elemental play enables Bonfire's draw");
    }

    private static void Duskbat()
    {
        foreach (var (previous, spaces) in new[] { (true, 3), (false, 3), (false, 2) })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "GIL_508", "CS2_008" }, startingBoard: Enumerable.Repeat("CS2_231", 7 - spaces).ToArray());
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_008"), player.Hero);
            if (previous) Check(game.Process(EndTurnTask.Any(player)) && game.Process(EndTurnTask.Any(player.Opponent)), "reach the following turn with the hero still wounded");
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_508"));
            var tokens = player.BoardZone.Where(m => m.Card.Id == "GIL_508t").ToArray();
            Check(player.Hero.Damage == 1 && tokens.Length == (previous ? 0 : spaces - 1) &&
                tokens.All(m => m.AttackDamage == 1 && m.Health == 1), "Duskbat uses this turn's damage and summons at most the free space");
        }
        Console.WriteLine("PASS M7 mechanic GIL_508 GIL_508t: same-turn self-damage, prior-turn wound control and available board slots");
    }

    private static void PlayAndDrawObservers()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_044", "CS2_023" }, startingBoard: new[] { "GIL_640" });
        var player = game.Player1;
        var collector = player.BoardZone.Single();
        int collectorAttack = collector.AttackDamage;
        int collectorHealth = collector.Health;
        int collectorGains = (collector.OngoingEffect as OngoingEnchant)?.Count ?? 0;
        var adventurer = (Minion)player.HandZone.Single(c => c.Card.Id == "EX1_044");
        PlayCard(game, player, adventurer);
        Check(!HasAttachment(adventurer, "EX1_044e"), "Questing Adventurer does not count its own play");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_023"));
        Check(adventurer.AttackDamage == adventurer.Card.ATK + 1 && adventurer.Health == adventurer.Card.Health + 1 &&
            HasAttachment(adventurer, "EX1_044e"), $"Questing Adventurer gains +1/+1 for the spell, got {adventurer.AttackDamage}/{adventurer.Health}");
        Check(collector.AttackDamage == collectorAttack + 2 && collector.Health == collectorHealth + 2 &&
            HasAttachment(collector, "GIL_640e") && collector.OngoingEffect is OngoingEnchant gains && gains.Count == collectorGains + 2,
            $"Curio Collector gains +2/+2 for two draws, went from {collectorAttack}/{collectorHealth} to {collector.AttackDamage}/{collector.Health}");
        Generic.Draw(player.Opponent);
        PlayToHand(player, "CS2_008");
        Check(adventurer.AttackDamage == adventurer.Card.ATK + 1 && collector.AttackDamage == collectorAttack + 2,
            "an opponent's draw and a generated friendly card do not count as friendly play or draw");
        Console.WriteLine("PASS M7 mechanic EX1_044 EX1_044e GIL_640 GIL_640e: distinct play and draw triggers, attachments, and non-draw controls");
    }

    private static void DeathListeners()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "EX1_531", "EX1_595", "CS2_120", "CS2_231" }, p2Board: new[] { "CS2_120" });
        var player = game.Player1;
        var hyena = player.BoardZone.First();
        int deck = player.DeckZone.Count;
        player.Opponent.BoardZone.Single().Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(player.DeckZone.Count == deck && !HasAttachment(hyena, "EX1_531e"), "enemy deaths trigger neither friendly observer");
        foreach (var minion in player.BoardZone.Where(m => m.Card.Id is "CS2_120" or "CS2_231").ToArray()) minion.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(hyena.AttackDamage == hyena.Card.ATK + 2 && hyena.Health == hyena.Card.Health + 1 && HasAttachment(hyena, "EX1_531e") &&
            player.DeckZone.Count == deck - 2, "one Beast death buffs Hyena and both friendly deaths each make Cult Master draw");
        Console.WriteLine("PASS M7 mechanic EX1_531 EX1_531e EX1_595: opposing death exclusion, exact Beast attachment, and separate draws for simultaneous friendly deaths");
    }

    private static void TurnEndGifts()
    {
        foreach (var (source, pool) in new[] { ("EX1_572", new[] { "DREAM_01", "DREAM_02", "DREAM_03", "DREAM_04", "DREAM_05" }),
            ("ICC_314", Enumerable.Range(1, 8).Select(i => "ICC_314t" + i).ToArray()) })
        {
            var observed = new HashSet<string>();
            foreach (int seed in Enumerable.Range(1, 56))
            {
                var game = HeroFight("GILA_900h", startingBoard: new[] { source }, seed: seed, history: false);
                var player = game.Player1;
                var oldHand = player.HandZone.Select(c => c.Id).ToHashSet();
                int deck = player.DeckZone.Count;
                Check(game.Process(EndTurnTask.Any(player)), source + " settles its owner-end trigger");
                var gift = player.HandZone.Single(c => !oldHand.Contains(c.Id));
                Check(pool.Contains(gift.Card.Id) && player.DeckZone.Count == deck, source + " creates a card in hand from the exact entourage");
                observed.Add(gift.Card.Id);
                int hand = player.HandZone.Count;
                Check(game.Process(EndTurnTask.Any(player.Opponent)) && player.HandZone.Count == hand + 1 && player.DeckZone.Count == deck - 1,
                    source + " gives nothing on the opponent's end turn beyond the next friendly turn draw");
            }
            Check(observed.SetEquals(pool), source + " can produce every printed entourage member");
            Console.WriteLine($"PASS M7 mechanic {source}: every printed reward is reachable and only the owner end step generates one");
        }
    }

    private static void CobaltScalebane()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "ICC_029", "GILA_601", "CS2_182" }, p2Board: new[] { "CS2_182" });
        var player = game.Player1;
        var dragon = player.BoardZone.First();
        var cannon = player.BoardZone[1];
        var yeti = player.BoardZone.Last();
        Check(game.Process(EndTurnTask.Any(player)) && yeti.AttackDamage == 7 && HasAttachment(yeti, "ICC_029e") &&
            dragon.AttackDamage == dragon.Card.ATK && cannon.AttackDamage == 0 && player.Opponent.BoardZone.Single().AttackDamage == 4,
            "Scalebane's end-step buff chooses the sole eligible friendly target");
        Check(game.Process(EndTurnTask.Any(player.Opponent)) && yeti.AttackDamage == 7, "Scalebane does not trigger on the opposing end step");
        Console.WriteLine("PASS M7 mechanic ICC_029 ICC_029e: exact Attack buff at friendly end step, excluding itself, the Cannon and opposing minions");
    }
}
