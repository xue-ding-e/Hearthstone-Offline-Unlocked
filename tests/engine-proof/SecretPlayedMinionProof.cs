using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class SecretPlayedMinionProof
{
    [GroupProof("secret-played-minion")]
    internal static void Run()
    {
        foreach (var (id, hero) in new[] {
            ("EX1_294", CardClass.MAGE), ("EX1_609", CardClass.HUNTER), ("EX1_379", CardClass.PALADIN),
            ("ICC_082", CardClass.MAGE) })
        {
            var game = new Game(new GameConfig { RandomSeed = 3, StartPlayer = 1, Shuffle = false,
                SkipMulligan = true, Player1HeroClass = hero, Player2HeroClass = CardClass.WARRIOR });
            game.StartGame();
            var owner = game.Player1;
            var enemy = game.Player2;
            var secret = Play(game, owner, id);
            End(game);

            // Model a played minion whose death has resolved and whose pending-death flag has been cleared.
            var doomed = Cards.FromId("CS2_231").Clone();
            doomed.Tags[GameTag.BATTLECRY] = 1;
            doomed.Power = new Power { PowerTask = new CustomTask((g, _, source, _, _) =>
            {
                var minion = (Minion)source;
                minion.Destroy();
                g.DeathProcessingAndAuraUpdate();
                minion.ToBeDestroyed = false;
            }) };
            var victim = (Minion)Entity.FromCard(enemy, doomed, zone: enemy.HandZone);
            PlayEntity(game, enemy, victim);
            Core2026Proof.Check(victim.Zone == enemy.GraveyardZone && !victim.ToBeDestroyed,
                $"{id}: played minion finished dying (zone {victim.Zone.Type}, pending death {victim.ToBeDestroyed})");
            Core2026Proof.Check(secret.Zone == owner.SecretZone && owner.BoardZone.Count == 0,
                id + " stays hidden after the played minion dies");

            if (id != "ICC_082")
            {
                Play(game, enemy, "CORE_BT_156");
                Core2026Proof.Check(secret.Zone == owner.SecretZone, id + " stays hidden when the played minion is Untouchable");
            }

            var live = (Minion)Play(game, enemy, "CS2_200");
            Core2026Proof.Check(secret.Zone != owner.SecretZone, id + " reveals on a surviving minion");
            Core2026Proof.Check(id switch {
                "EX1_294" => owner.BoardZone.Single().Card.Id == live.Card.Id,
                "EX1_609" => live.Zone == enemy.BoardZone && live.Damage == 6,
                "ICC_082" => owner.HandZone.Count(c => c.Card.Id == live.Card.Id) == 2,
                _ => live.Health == 1
            }, id + " resolves on the surviving minion");
        }
        FrozenCloneAfterRunes(fullHand: false);
        FrozenCloneAfterRunes(fullHand: true);
        FrozenCloneAfterCthun(history: false, friendlyBuff: 0);
        FrozenCloneAfterCthun(history: true, friendlyBuff: 0);
        FrozenCloneAfterCthun(history: true, friendlyBuff: 2);
        RunesSkipsZeroHealth();
        Console.WriteLine("PASS played-minion secrets handle departed, Dormant and mortally wounded minions");
    }

    private static void FrozenCloneAfterCthun(bool history, int friendlyBuff)
    {
        var game = new Game(new GameConfig { RandomSeed = 3, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, History = history, Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.DRUID,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        game.StartGame();
        var owner = game.Player1;
        var enemy = game.Player2;
        if (friendlyBuff > 0) new RitualTask(friendlyBuff).Process(game, owner, owner.Hero, null);
        var secret = Play(game, owner, "ICC_082");
        while (owner.HandZone.Count < 8) Add(owner, "CS2_182");
        End(game);
        new RitualTask(9).Process(game, enemy, enemy.Hero, null);
        int damage = owner.Hero.Damage;
        var cthun = (Minion)Play(game, enemy, "OG_280");
        Core2026Proof.Check(cthun.AttackDamage == 15 && cthun.BaseHealth == 15 && owner.Hero.Damage == damage + 15,
            "C'Thun enters as a 15/15 and completes its Battlecry");
        var copies = owner.HandZone.Where(card => card.Card.Id == cthun.Card.Id).ToArray();
        Core2026Proof.Check(secret.Zone == owner.GraveyardZone && owner.HandZone.IsFull && copies.Length == 2
            && copies[0].Id != copies[1].Id, "Frozen Clone fills both hand slots with distinct C'Thun copies");
        Core2026Proof.Check(copies.All(copy => copy[GameTag.ATK] == 6 + friendlyBuff && copy[GameTag.HEALTH] == 6 + friendlyBuff),
            "Frozen Clone's hand copies use the recipient's ritual stats");
        if (history)
            Core2026Proof.Check(!game.PowerHistory.Last.OfType<PowerHistoryBlockStart>().Any(block =>
                block.BlockType == BlockType.TRIGGER && copies.Any(copy => copy.Id == block.Source)),
                "initializing the copies must not interrupt Frozen Clone's creation history");
        End(game);
        Core2026Proof.Check(game.CurrentPlayer == owner && game.State == State.RUNNING, "turn returns to the secret owner");
    }

    private static void FrozenCloneAfterRunes(bool fullHand)
    {
        var game = new Game(new GameConfig { RandomSeed = 3, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR });
        game.StartGame();
        var owner = game.Player1;
        var runes = Play(game, owner, "CORE_LOOT_101");
        var clone = Play(game, owner, "ICC_082");
        if (fullHand)
            while (!owner.HandZone.IsFull) Add(owner, "CS2_182");
        End(game);
        var victim = Play(game, owner.Opponent, "CS2_231");
        Core2026Proof.Check(runes.Zone != owner.SecretZone && victim.Zone == owner.Opponent.GraveyardZone,
            "Explosive Runes triggers first and mortally wounds the played Wisp");
        Core2026Proof.Check((clone.Zone == owner.SecretZone) == fullHand
            && owner.HandZone.Count(c => c.Card.Id == victim.Card.Id) == (fullHand ? 0 : 2),
            "Frozen Clone copies the mortally wounded Wisp while still on board if hand has space");
    }

    private static void RunesSkipsZeroHealth()
    {
        var game = new Game(new GameConfig { RandomSeed = 3, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR });
        game.StartGame();
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var runes = Play(game, owner, "CORE_LOOT_101");
        End(game);
        var wisp = (Minion)Add(enemy, "CS2_231");
        wisp.BaseHealth = 0;
        Core2026Proof.Check(wisp.IsDead && !wisp.ToBeDestroyed, "zero-Health Wisp has no pending-death flag");
        int health = enemy.Hero.Health;
        PlayEntity(game, enemy, wisp);
        Core2026Proof.Check(runes.Zone == owner.SecretZone && enemy.Hero.Health == health,
            "Explosive Runes stays hidden and deals no excess damage on a zero-Health Wisp");
        Core2026Proof.Check(wisp.Zone == enemy.BoardZone && wisp.Health == 0 && !wisp.ToBeDestroyed,
            "zero-Health play reached the board without a pending death");
    }
}
