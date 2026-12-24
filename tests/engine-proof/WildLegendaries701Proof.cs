using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class WildLegendaries701Proof
{
    [GroupProof("janalai-hero-power-damage")]
    internal static void Janalai()
    {
        foreach (int hits in new[] { 0, 7, 8, 9 })
        {
            var game = NewGame();
            var player = game.CurrentPlayer;
            var enemy = player.Opponent;
            var held = Add(player, "TRL_316");
            Core2026Proof.Check(held.Card[GameTag.PLAYER_TAG_THRESHOLD_TAG_ID] == (int)GameTag.NUM_HERO_POWER_DAMAGE_THIS_GAME
                && held.Card[GameTag.PLAYER_TAG_THRESHOLD_VALUE] == 8, "Jan'alai exposes its client progress counter");

            Play(game, player, "CS2_029", enemy.Hero);
            Play(game, player, "CS2_029", enemy.Hero);
            Core2026Proof.Check(player.NumHeroPowerDamageThisGame == 0 && !PoweredUp.IsMet(held),
                "12 spell damage leaves Jan'alai unpowered");

            End(game);
            enemy.BaseMana = 10;
            Core2026Proof.Check(game.Process(HeroPowerTask.Any(enemy, player.Hero)), "opponent's Fireblast accepted");
            Core2026Proof.Check(enemy.NumHeroPowerDamageThisGame == 1 && player.NumHeroPowerDamageThisGame == 0,
                "opponent's Hero Power damage stays on their own counter");
            End(game);

            for (int i = 1; i <= hits; i++)
            {
                player.BaseMana = 10;
                if (i == 2) enemy.Hero.Armor = 1;
                var target = i == 1 ? (ICharacter)Summon(enemy, "CS2_182") : enemy.Hero;
                int cursor = game.PowerHistory.Full.Count;
                Core2026Proof.Check(game.Process(HeroPowerTask.Any(player, target)), "Fireblast accepted");
                if (i == 2) Core2026Proof.Check(enemy.Hero.Armor == 0, "Fireblast damage absorbed by Armor still counts for Jan'alai");
                Core2026Proof.Check(player.NumHeroPowerDamageThisGame == i, $"Jan'alai counts Fireblast damage {i}");
                Core2026Proof.Check(game.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryTagChange>().Any(row =>
                    row.EntityId == player.Id && row.Tag == GameTag.NUM_HERO_POWER_DAMAGE_THIS_GAME && row.Value == i),
                    $"client history publishes Jan'alai progress {i}");
                Core2026Proof.Check(PoweredUp.IsMet(held) == (i >= 8), $"Jan'alai hand glow at {i} Hero Power damage");
                End(game);
                End(game);
            }

            var damage = game.HistoryFacts.Query.Damage()
                .Where(f => f.SourceControllerId == player.Id && f.SourceKind == CardType.HERO_POWER).ToArray();
            Core2026Proof.Check(damage.Sum(f => f.Amount) == hits,
                "Hero Power counter matches the player's resolved damage facts");

            PlayEntity(game, player, held);
            var summons = player.BoardZone.Where(m => m.Id != held.Id).ToArray();
            if (hits < 8)
                Core2026Proof.Check(summons.Length == 0, $"Jan'alai summons nothing at {hits} Hero Power damage");
            else
            {
                Core2026Proof.Check(summons.Length == 1 && summons[0].Card.Id == "EX1_298", $"Jan'alai summons Ragnaros at {hits} damage");
                Kill(game, enemy.BoardZone.Single());
                int before = enemy.Hero.Health;
                End(game);
                Core2026Proof.Check(enemy.Hero.Health == before - 8, "summoned Ragnaros fires at end of turn");
            }
        }
        Console.WriteLine("PASS Jan'alai progress, glow and Battlecry at 0, 7, 8 and 9 Hero Power damage");
    }

    [GroupProof("neptulon-hand-attacks")]
    internal static void Neptulon()
    {
        foreach (bool history in new[] { false, true }) NeptulonAttacks(history);
        Console.WriteLine("PASS Neptulon replacement attacks against minion and hero, and direct attack without Hands");
    }

    private static void NeptulonAttacks(bool history)
    {
        var game = NewGame(history);
        var player = game.CurrentPlayer;
        var enemy = player.Opponent;
        var body = (Minion)Play(game, player, "TID_712");
        var hands = ColossalRules.AppendagesOf(body).ToArray();
        Core2026Proof.Check(hands.Select(m => m.Card.Id).SequenceEqual(new[] { "TID_712t", "TID_712t2" }), "both Colossal Hands summoned");

        var defender = Summon(enemy, "CS2_200");
        defender.BaseHealth = 20;
        defender.AttackDamage = 10;
        Core2026Proof.Check(!body.IsValidAttackTarget(enemy.Hero), "Neptulon's Rush still forbids attacking the enemy hero on entry");
        AttackWithHands(game, body, hands, defender);

        End(game);
        End(game);
        AttackWithHands(game, body, hands, enemy.Hero);

        foreach (var hand in hands) Kill(game, hand);
        int before = enemy.Hero.Health;
        Core2026Proof.Check(game.Process(MinionAttackTask.Any(player, body, enemy.Hero)), "second Windfury attack accepted");
        var hit = game.HistoryFacts.Query.Damage().Last();
        Core2026Proof.Check(enemy.Hero.Health == before - body.AttackDamage && hit.SourceId == body.Id && hit.VictimId == enemy.Hero.Id,
            "with no Hands, Neptulon's second Windfury attack hits the hero directly");
        Core2026Proof.Check(body.NumAttacksThisTurn == 2 && body.IsExhausted, "Neptulon spends both Windfury attacks");
    }

    private static void AttackWithHands(Game game, Minion body, Minion[] hands, ICharacter target)
    {
        var history = game.HistoryFacts.Query;
        int firstHit = history.Damage().Count();
        int before = target.Health;
        int expected = hands.Sum(hand => hand.AttackDamage);
        Core2026Proof.Check(game.Process(MinionAttackTask.Any(body.Controller, body, target)), "Neptulon attack accepted without clearing exhaustion");
        var hits = history.Damage().Skip(firstHit).ToArray();
        Core2026Proof.Check(target.Health == before - expected && hits.Select(hit => hit.SourceId).SequenceEqual(hands.Select(hand => hand.Id))
            && hits.All(hit => hit.VictimId == target.Id && hit.Cause == HistoryDamageCause.Combat),
            $"both Hands deal combat damage to {target.Card.Type}");
        Core2026Proof.Check(body.Damage == 0 && body.NumAttacksThisTurn == 1
            && hands.All(hand => hand.Damage == 0 && hand.NumAttacksThisTurn == 0),
            "Neptulon spends one attack without retaliation and the immune Hands keep their own attack budgets");
    }

    private static Game NewGame(bool history = true)
    {
        var filler = Cards.FromId("CS2_182");
        var game = new Game(new GameConfig
        {
            RandomSeed = 7, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = history,
            FormatType = FormatType.FT_WILD, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = Enumerable.Repeat(filler, 30).ToList(), Player2Deck = Enumerable.Repeat(filler, 30).ToList()
        });
        game.StartGame();
        return game;
    }
}
