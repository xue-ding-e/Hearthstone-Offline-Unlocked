using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class HeistProgressChecks
{
    internal static void CheckLoadouts(RunAdmission admission, Action<bool, string> check)
    {
        foreach (var difficulty in admission.Definition.Difficulties())
        {
            var engine = new RunEngine(admission, difficulty: difficulty);
            foreach (var start in admission.Definition.Classes)
            {
                var cls = start.Class[0] + start.Class.Substring(1).ToLowerInvariant();
                for (int i = 1; i <= 2; i++)
                {
                    var power = Cards.FromId("DALA_" + cls + "_HP" + i);
                    var loadout = new RunLoadout {
                        HeroId = start.Hero, HeroPowerId = Cards.FromAssetId(power.AssetId).Id, Deck = start.Deck,
                        StarterDeckId = "1", Difficulty = difficulty,
                    };
                    var state = engine.Start(start.Class, start.Hero, 123, chapterId: "dalaran-bank", loadout: loadout);
                    check(engine.NextEncounter(state).ToSpec(admission.Definition).PlayerHeroPower == power.Id,
                        difficulty + " admits and stages " + power.Id);
                }
            }
        }
    }

    internal static void Run(RunDefinition definition, Action<bool, string> check)
    {
        Game Match(string boss)
        {
            var game = new Game(new GameConfig {
                Player1HeroCard = Cards.FromId("DALA_Squeamlish"), Player1HeroPower = Cards.FromId("CS2_017"),
                Player2HeroCard = Cards.FromId(boss), Player2HeroPower = Cards.FromId("CS2_034"),
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
                StartPlayer = 1, ForceFirstPlayer = true, Shuffle = false, SkipMulligan = true, SkipCoin = true,
            });
            game.StartGame();
            return game;
        }

        IReadOnlyDictionary<string, long> Settle(Game game, RunFightResult result)
        {
            int? health = game.Player2.Hero.Health;
            definition.SettleMatch(game, 0, ref result, ref health, new List<RunDeckEdit>(), out var counters);
            return counters;
        }

        var gameInPlay = Match("DALA_BOSS_01h");
        var player = gameInPlay.Player1;
        var enemy = gameInPlay.Player2;
        check(Settle(gameInPlay, RunFightResult.Won)["draws"] == 1, "Heist draw counter excludes the opening hand");

        void Play(string id, IPlayable target = null, int choice = 0)
        {
            var owner = gameInPlay.CurrentPlayer;
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            var card = Generic.DrawCard(owner, Cards.FromId(id));
            check(gameInPlay.Process(PlayCardTask.Any(owner, card, target, chooseOne: choice)), "Heist fixture plays " + id);
        }

        Minion Summon(Controller owner, string id)
        {
            var minion = (Minion)Entity.FromCard(owner, Cards.FromId(id));
            Generic.SummonBlock(gameInPlay, minion, -1, owner.Hero);
            return minion;
        }

        var shielded = Summon(player, "EX1_008");
        var yeti = Summon(enemy, "CS2_182");
        var enemyAmalgam = Summon(enemy, "GIL_681");
        var enemyShielded = Summon(enemy, "EX1_008");
        foreach (string id in new[] { "CS2_172", "UNG_809", "CS2_146", "CS2_051", "CS2_065", "GIL_681" })
            Summon(player, id);

        player.BaseMana = 10;
        check(gameInPlay.Process(HeroPowerTask.Any(player)), "Heist fixture uses Shapeshift");
        Play("CS2_005"); // Claw
        Play("CS2_011"); // Savage Roar buffs both the hero and the board.
        Play("EX1_154", yeti, choice: 2); // Wrath's damage-and-draw choice
        Play("EX1_289"); // Ice Barrier
        Play("CS2_024", shielded); // Frostbolt removes a friendly shield and freezes the minion.
        Play("CS2_026"); // Frost Nova freezes each of three opposing minions.
        Play("EX1_238", yeti); // Lightning Bolt
        Play("CS2_089", yeti); // Holy Light restores four actual Health.
        Play("EX1_409"); // Upgrade! equips a weapon through a spell.
        Play("CS2_106"); // Fiery War Axe replaces the weapon.
        check(gameInPlay.Process(HeroAttackTask.Any(player, enemyAmalgam)), "Heist fixture attacks a minion with the hero");
        enemyShielded.TakeDamage(player.Hero, 1);
        check(gameInPlay.Process(EndTurnTask.Any(player)), "Heist fixture passes to the boss");
        Play("CS2_008", yeti); // Opponent damage and healing must not count.
        Play("CS2_089", yeti);
        Play("EX1_238", player.BoardZone.First(minion => !minion.IsFrozen));

        var expected = new long[] { 1, 5, 1, 2, 2, 4, 2, 1, 4, 9, 2, 2, 2, 1, 1, 2, 3, 3 };
        foreach (var result in new[] { RunFightResult.Won, RunFightResult.Lost })
        {
            var counters = Settle(gameInPlay, result);
            var values = new Dictionary<int, long[]>();
            definition.PopulateClientSaveData(values, RunDifficulty.Normal, false,
                (hero, key) => counters[key], null, null);
            for (int i = 0; i < expected.Length; i++)
                check(values[314 + i].Single() == expected[i],
                    $"Heist {result} subkey {314 + i} expected {expected[i]}, got {values[314 + i].Single()}");
        }
        check(Settle(gameInPlay, RunFightResult.Won).OrderBy(row => row.Key).SequenceEqual(
            Settle(Game.LoadSnapshot(gameInPlay.SaveSnapshot()), RunFightResult.Won).OrderBy(row => row.Key)),
            "Heist progress survives a match snapshot");
        foreach (var result in new[] { RunFightResult.Tied, RunFightResult.Escaped, RunFightResult.Interrupted })
            check(Settle(gameInPlay, result) == null, "Heist skips settlement for " + result);
        foreach (string host in new[] { "DALA_BOSS_99h", "DALA_BOSS_98h" })
            check(Settle(Match(host), RunFightResult.Won) == null, "Heist skips tavern host " + host);
    }
}
