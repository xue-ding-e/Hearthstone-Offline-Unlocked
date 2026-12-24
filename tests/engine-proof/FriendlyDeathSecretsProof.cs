using HsSim;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class FriendlyDeathSecretsProof
{
    private const string Duplicate = "FP1_018", CheatDeath = "LOOT_204";
    private const string SmallPyros = "UNG_027", MediumPyros = "UNG_027t2", LargePyros = "UNG_027t4";

    private static void Check(bool condition, string message) => Core2026Proof.Check(condition, message);

    private static Game Darkness() =>
        DungeonRunRound1Proof.Fight("LOOTA_BOSS_49h", hand: Enumerable.Repeat("LOOTA_BOSS_49t2", 3).ToArray());

    private static void FillHand(Controller player, int size)
    {
        while (player.HandZone.Count < size) Add(player, "CS2_231");
    }

    private static void Copies(Controller player, IPlayable secret, Minion victim, int count)
    {
        var copies = player.HandZone.Where(card => card[GameTag.DISPLAYED_CREATOR] == secret.Id).ToArray();
        Check(copies.Length == count && copies.All(card => card.Id != victim.Id && card.Card.Id == victim.Card.Id
            && card.Cost == victim.Card.Cost && card[GameTag.ATK] == victim.Card.ATK &&
            card[GameTag.HEALTH] == victim.Card.Health && card[GameTag.DAMAGE] == 0),
            "Duplicate adds " + count + " fresh copies of " + victim.Card.Id);
        Check((secret.Zone == player.SecretZone) == (count == 0) && secret[GameTag.REVEALED] == (count == 0 ? 0 : 1),
            "Duplicate reveals and leaves the Secret zone only when it creates a copy");
    }

    [GroupProof("dungeon-run-duplicate")]
    internal static void DungeonRunDuplicate()
    {
        var combat = Darkness();
        var victim = (Minion)Play(combat, combat.Player1, "CS2_182");
        var secret = Play(combat, combat.Player1, Duplicate);
        End(combat);
        var summonDarkspawn = combat.Player2.Options().Single(task => task.PlayerTaskType == PlayerTaskType.HERO_POWER);
        Check(combat.Process(summonDarkspawn), "The Darkness summons a Darkspawn");
        var darkspawn = combat.Player2.BoardZone.Single();
        End(combat);
        End(combat);

        foreach (var game in new[] { combat, combat.CloneExact(history: true), Game.LoadSnapshot(combat.SaveSnapshot()) })
        {
            var attack = game.Player2.Options().Single(task => task.PlayerTaskType == PlayerTaskType.MINION_ATTACK
                && task.Source.Id == darkspawn.Id && task.Target.Id == victim.Id);
            Check(game.Process(attack), "Darkspawn attacks on its next turn");
            Copies(game.Player1, game.IdEntityDic[secret.Id], (Minion)game.IdEntityDic[victim.Id], 2);
            Check(Canonical.State(game) == Canonical.State(combat), "Duplicate combat result survives exact clone and snapshot");
        }

        foreach (string spell in new[] { "CS2_057", "CS2_234" })
        {
            var game = Darkness();
            var target = (Minion)Play(game, game.Player1, "CS2_172");
            var duplicate = Play(game, game.Player1, Duplicate);
            End(game);
            Play(game, game.Player2, spell, target);
            Copies(game.Player1, duplicate, target, 2);
        }

        var effect = Darkness();
        var collateral = (Minion)Play(effect, effect.Player1, "CS2_172");
        var response = Play(effect, effect.Player1, Duplicate);
        End(effect);
        var abomination = (Minion)Play(effect, effect.Player2, "EX1_097");
        Play(effect, effect.Player2, "CS2_057", abomination);
        Copies(effect.Player1, response, collateral, 2);

        var ownTurn = Darkness();
        var friendly = (Minion)Play(ownTurn, ownTurn.Player1, "CS2_172");
        var waiting = Play(ownTurn, ownTurn.Player1, Duplicate);
        Play(ownTurn, ownTurn.Player1, "CS2_234", friendly);
        Copies(ownTurn.Player1, waiting, friendly, 0);
        End(ownTurn);
        var enemy = (Minion)Play(ownTurn, ownTurn.Player2, "CS2_172");
        Play(ownTurn, ownTurn.Player2, "CS2_234", enemy);
        Copies(ownTurn.Player1, waiting, enemy, 0);

        foreach (int hand in new[] { 8, 9, 10 })
        {
            var game = Darkness();
            var target = (Minion)Play(game, game.Player1, "CS2_172");
            var duplicate = Play(game, game.Player1, Duplicate);
            FillHand(game.Player1, hand);
            End(game);
            Play(game, game.Player2, "CS2_234", target);
            Copies(game.Player1, duplicate, target, 10 - hand);
        }
    }

    [GroupProof("duplicate-death-eligibility")]
    internal static void DuplicateDeathEligibility()
    {
        var weapon = Darkness();
        Play(weapon, weapon.Player1, "CS2_106");
        var victim = (Minion)Play(weapon, weapon.Player1, "CS2_172");
        var waiting = Play(weapon, weapon.Player1, Duplicate);
        End(weapon);
        Play(weapon, weapon.Player2, "EX1_066");
        Check(weapon.Player1.Hero.Weapon == null, "Ooze destroys the friendly weapon");
        Copies(weapon.Player1, waiting, victim, 0);
        Play(weapon, weapon.Player2, "CS2_234", victim);
        Copies(weapon.Player1, waiting, victim, 2);
    }

    [GroupProof("duplicate-death-batch")]
    internal static void DuplicateDeathBatch()
    {
        var batch = Darkness();
        var first = (Minion)Play(batch, batch.Player1, "CS2_172");
        var latest = (Minion)Play(batch, batch.Player1, "CS2_182");
        Play(batch, batch.Player1, "CS2_092", first);
        Check(first.AttackDamage == first.Card.ATK + 4 && first.Health == first.Card.Health + 4,
            "Blessing of Kings buffs the Duplicate victim before it dies");
        var response = Play(batch, batch.Player1, Duplicate);
        End(batch);
        Play(batch, batch.Player2, "EX1_312");
        Check(first.IsDead && latest.IsDead, "Twisting Nether killed both minions");
        Copies(batch.Player1, response, first, 2);

        var scientist = Darkness();
        var owner = scientist.Player1;
        var queuedSecret = Entity.FromCard(owner, Cards.FromId(Duplicate));
        owner.DeckZone.Add(queuedSecret);
        Play(scientist, owner, "FP1_004");
        var sameBatch = (Minion)Play(scientist, owner, "CS2_172");
        End(scientist);
        Play(scientist, scientist.Player2, "EX1_312");
        Copies(owner, queuedSecret, sameBatch, 0);
        var laterBatch = Summon(owner, "CS2_172");
        Play(scientist, scientist.Player2, "CS2_234", laterBatch);
        Copies(owner, queuedSecret, laterBatch, 2);
    }

    [GroupProof("duplicate-death-order")]
    internal static void DuplicateDeathOrder()
    {
        foreach (bool secretFirst in new[] { false, true })
        {
            var game = Darkness();
            var owner = game.Player1;
            var duplicate = secretFirst ? Play(game, owner, Duplicate) : null;
            var hoarder = (Minion)Play(game, owner, "EX1_096");
            duplicate ??= Play(game, owner, Duplicate);
            FillHand(owner, 9);
            End(game);
            Play(game, game.Player2, "CS2_234", hoarder);
            Copies(owner, duplicate, hoarder, secretFirst ? 1 : 0);
        }

        var returned = DungeonRunRound1Proof.Fight("LOOTA_BOSS_18h");
        var cheatDeath = Play(returned, returned.Player1, CheatDeath);
        var duplicateAfter = Play(returned, returned.Player1, Duplicate);
        var ownerWithSecrets = returned.Player1;
        var minion = (Minion)ownerWithSecrets.DeckZone.First();
        SabberStoneCore.Actions.Generic.Draw(ownerWithSecrets, minion);
        PlayEntity(returned, ownerWithSecrets, minion);
        End(returned);
        Play(returned, returned.Player2, "CS2_076", minion);
        Check(cheatDeath.Zone == ownerWithSecrets.GraveyardZone && ownerWithSecrets.HandZone.Contains(minion)
            && minion.Cost == minion.Card.Cost - 2, "Cheat Death discounts the original starting-deck minion");
        Copies(ownerWithSecrets, duplicateAfter, minion, 2);
        End(returned);
        Play(returned, ownerWithSecrets, "TLC_364");
        Check(minion.Cost == minion.Card.Cost - 2 && ownerWithSecrets.HandZone
            .Where(c => c[GameTag.DISPLAYED_CREATOR] == duplicateAfter.Id).All(c => c.Cost == minion.Card.Cost - 1),
            "Story of the Waygate discounts only Duplicate's generated copies");
    }

    [GroupProof("cheat-death-pyros")]
    internal static void CheatDeathPyros()
    {
        foreach (bool secretFirst in new[] { false, true })
        foreach (int hand in new[] { 8, 9, 10 })
        foreach (var forms in new (string Original, string Next, int OriginalSize, int NextSize)[]
                 { (SmallPyros, MediumPyros, 2, 6), (MediumPyros, LargePyros, 6, 10) })
        {
            var game = Darkness();
            var owner = game.Player1;
            var secret = secretFirst ? Play(game, owner, CheatDeath) : null;
            var baseForm = (Minion)Play(game, owner, forms.Original);
            secret ??= Play(game, owner, CheatDeath);
            FillHand(owner, hand);
            End(game);
            Play(game, game.Player2, forms.OriginalSize == 2 ? "CS2_234" : "EX1_622", baseForm);
            bool originalReturns = hand == 8 || hand == 9 && secretFirst;
            bool nextFormReturns = hand == 8 || hand == 9 && !secretFirst;
            string message = $"Pyros ({forms.OriginalSize}/{forms.OriginalSize}), secret first={secretFirst}, hand={hand}";
            Check(owner.HandZone.Count == hand + (originalReturns ? 1 : 0) + (nextFormReturns ? 1 : 0),
                message + ": each return occupies one available slot");
            var discounted = owner.HandZone.SingleOrDefault(card => card.Card.Id == forms.Original);
            Check((discounted != null) == originalReturns && (!originalReturns ||
                discounted == baseForm && discounted.Cost == forms.OriginalSize - 2
                && discounted[GameTag.ATK] == forms.OriginalSize && discounted[GameTag.HEALTH] == forms.OriginalSize),
                message + ": Cheat Death returns the discounted original if a slot remains");
            var nextForm = owner.HandZone.SingleOrDefault(card => card.Card.Id == forms.Next);
            Check((nextForm != null) == nextFormReturns && (!nextFormReturns ||
                nextForm.Id != baseForm.Id && nextForm.Cost == forms.NextSize && nextForm[GameTag.ATK] == forms.NextSize &&
                nextForm[GameTag.HEALTH] == forms.NextSize), message + ": Deathrattle adds the next form at its printed cost if a slot remains");
            Check((secret.Zone == owner.SecretZone) == !originalReturns, message + ": Cheat Death stays with a full hand");
        }

        var alive = Darkness();
        var living = (Minion)Play(alive, alive.Player1, SmallPyros);
        Play(alive, alive.Player1, "ICC_052", living);
        Check(!alive.Player1.BoardZone.Contains(living) && alive.Player1.HandZone.Any(card => card.Card.Id == MediumPyros),
            "Play Dead still replaces a living Pyros with its next form");
    }
}
