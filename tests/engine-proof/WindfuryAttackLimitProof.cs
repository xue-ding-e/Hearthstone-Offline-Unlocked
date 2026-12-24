using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Issue #375: gaining Windfury through an enchant SET un-exhausted the minion whenever it had attacked at all, so
// Vicious Fledgling could Adapt Lightning Speed twice and attack three times. The un-exhaust now requires that the
// minion did not already have Windfury AND has attacks left under the new limit; nothing changes for a plain
// Windfury grant (still two attacks) and the counter resets next turn.
internal static class WindfuryAttackLimitProof
{
    private static Game NewGame() => new Game(new GameConfig { RandomSeed = 5, StartPlayer = 1, Shuffle = false,
        SkipMulligan = true, History = true, Logging = false,
        Player1HeroClass = CardClass.SHAMAN, Player2HeroClass = CardClass.WARRIOR });

    [GroupProof("windfury-attack-limit")]
    internal static void Run()
    {
        Fledgling();
        PlainWindfury();
        DirectWindfury();
        AuraWindfury();
        SilencedCharge();
        Console.WriteLine("PASS windfury attack limit: grants respect attack count and summoning sickness");
    }

    private static void GrantWindfury(Minion minion)
    {
        // Lightning Speed (UNG_999t7e) is the Adapt Windfury: an enchant SET WINDFURY 1.
        Generic.AddEnchantmentBlock(minion.Game, Cards.FromId("UNG_999t7e"), minion.Controller.Hero, minion);
        minion.Game.DeathProcessingAndAuraUpdate();
    }

    private static bool CanAttackOption(Minion minion, ICharacter target)
        => minion.Controller.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
            && t.Source?.Id == minion.Id && t.Target?.Id == target.Id);

    private static void Fledgling()
    {
        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        var fledgling = Summon(p, "UNG_075");
        // Two 1/7 Mogu'shan Wardens absorb the swings (1 retaliate each) without tripping the after-hero-attack Adapt.
        var first = Summon(p.Opponent, "EX1_396");
        var second = Summon(p.Opponent, "EX1_396");
        End(game); End(game);
        // Attack #1.
        Attack(game, fledgling, first);
        Core2026Proof.Check(fledgling.NumAttacksThisTurn == 1 && !CanAttackOption(fledgling, first), "one attack exhausts a plain attacker");
        // First grant: Windfury now allows a second attack.
        GrantWindfury(fledgling);
        Core2026Proof.Check(fledgling.HasWindfury && CanAttackOption(fledgling, second), "first Windfury grant wakes attack #2");
        Attack(game, fledgling, second);
        Core2026Proof.Check(fledgling.NumAttacksThisTurn == 2 && !CanAttackOption(fledgling, second), "two attacks exhaust under Windfury");
        // Re-grant (Adapting Lightning Speed again): must NOT unlock a third attack.
        GrantWindfury(fledgling);
        Core2026Proof.Check(!CanAttackOption(fledgling, second) && fledgling.NumAttacksThisTurn == 2,
            "re-granting Windfury does not unlock attack #3");
        Core2026Proof.Check(!game.Process(MinionAttackTask.Any(p, fledgling, second)),
            "third attack task refused");
        // Counter resets on the next owner turn.
        End(game); End(game);
        first.Damage = 0; second.Damage = 0; fledgling.Damage = 0;
        Core2026Proof.Check(fledgling.NumAttacksThisTurn == 0 && CanAttackOption(fledgling, second),
            "attack counter reset next turn");
        Attack(game, fledgling, second);
        Attack(game, fledgling, first);
        Core2026Proof.Check(fledgling.NumAttacksThisTurn == 2 && !CanAttackOption(fledgling, second),
            "reset turn still caps at two attacks");
    }

    private static void PlainWindfury()
    {
        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        var yeti = Summon(p, "CS2_182");
        End(game); End(game);
        Core2026Proof.Check(!yeti.HasWindfury, "fixture minion starts without Windfury");
        Attack(game, yeti, p.Opponent.Hero);
        Core2026Proof.Check(yeti.NumAttacksThisTurn == 1 && !CanAttackOption(yeti, p.Opponent.Hero), "plain minion exhausted after one attack");
        p.BaseMana = 10; p.UsedMana = 0;
        Play(game, p, "EX1_587", yeti); // Windspeaker: battlecry grants Windfury to the friendly target.
        Core2026Proof.Check(yeti.HasWindfury && CanAttackOption(yeti, p.Opponent.Hero), "granted Windfury wakes the second attack");
        Attack(game, yeti, p.Opponent.Hero);
        Core2026Proof.Check(yeti.NumAttacksThisTurn == 2 && !CanAttackOption(yeti, p.Opponent.Hero), "granted Windfury still caps at two");
    }

    private static void DirectWindfury()
    {
        var game = NewGame(); game.StartGame();
        var owner = game.CurrentPlayer;
        var attacker = Summon(owner, "CS2_182");
        var target = owner.Opponent.Hero;
        End(game); End(game);
        Attack(game, attacker, target);
        Core2026Proof.Check(!CanAttackOption(attacker, target), "plain attacker exhausted after its first attack");
        attacker.HasWindfury = true; // Enhance-o Mechano grants Windfury through this setter.
        Core2026Proof.Check(CanAttackOption(attacker, target), "direct Windfury grant wakes the second attack");
        Attack(game, attacker, target);
        attacker.HasWindfury = false;
        attacker.HasWindfury = true;
        Core2026Proof.Check(attacker.NumAttacksThisTurn == 2 && !CanAttackOption(attacker, target),
            "direct Windfury re-grant cannot wake a third attack");
    }

    private static void AuraWindfury()
    {
        var game = NewGame(); game.StartGame();
        var owner = game.CurrentPlayer;
        var attacker = Summon(owner, "CS2_182");
        var target = owner.Opponent.Hero;
        End(game); End(game);
        Attack(game, attacker, target);
        var windfury = new Effect(GameTag.WINDFURY, EffectOperator.ADD, 1);
        windfury.ApplyAuraTo(attacker);
        Core2026Proof.Check(CanAttackOption(attacker, target), "Windfury aura wakes the second attack");
        Attack(game, attacker, target);
        windfury.ApplyAuraTo(attacker);
        Core2026Proof.Check(!CanAttackOption(attacker, target), "a second aura grant cannot wake a third attack");
    }

    private static void SilencedCharge()
    {
        var game = NewGame(); game.StartGame();
        var owner = game.CurrentPlayer;
        var rider = (Minion)Play(game, owner, "CS2_124");
        var target = owner.Opponent.Hero;
        Core2026Proof.Check(game.Process(MinionAttackTask.Any(owner, rider, target)), "fresh Wolfrider attacks with Charge");
        rider.Silence();
        Core2026Proof.Check(!rider.HasCharge && !rider.IsRush && rider.IsExhausted, "Silence restores summoning sickness");
        GrantWindfury(rider);
        Core2026Proof.Check(rider.HasWindfury && rider.IsExhausted && !CanAttackOption(rider, target),
            "Windfury keeps the newly summoned, silenced Wolfrider exhausted");
        Core2026Proof.Check(!game.Process(MinionAttackTask.Any(owner, rider, target)) && rider.NumAttacksThisTurn == 1,
            "engine rejects a second attack from the silenced Wolfrider this turn");
    }
}
