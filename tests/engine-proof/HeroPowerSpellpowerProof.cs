using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Issue #363: Velen doubles damage from spells and hero powers. Atiesh only doubles spell damage.
internal static class HeroPowerSpellpowerProof
{
    private static Game NewGame(CardClass hero = CardClass.PRIEST) => new Game(new GameConfig {
        RandomSeed = 11, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false,
        Player1HeroClass = hero, Player2HeroClass = CardClass.WARRIOR,
        Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 8).ToList(),
        Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 8).ToList() });

    [GroupProof("hero-power-spellpower")]
    internal static void Run()
    {
        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        Play(game, p, "ICC_830");
        Core2026Proof.Check(p.Hero.HeroPower.Card.Id == "ICC_830p", "Shadowreaper Anduin installed Voidform");
        CheckPowerDamage(game, 2);
        Summon(p, "EX1_350");
        CheckPowerDamage(game, 4);
        Summon(p, "EX1_350");
        CheckPowerDamage(game, 8);
        new ReplaceHeroPower(Cards.FromId("EX1_625t")).Process(game, p, p.Hero, null);
        CheckPowerDamage(game, 8);

        foreach (var (velen, atiesh) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var mage = NewGame(CardClass.MAGE); mage.StartGame();
            var m = mage.Player1;
            m.BaseMana = 10;
            if (velen) Summon(m, "EX1_350");
            if (atiesh) Play(mage, m, "TIME_890t");
            int powerMultiplier = velen ? 2 : 1;
            CheckPowerDamage(mage, powerMultiplier);
            new ReplaceHeroPower(Cards.FromId("ICC_830p")).Process(mage, m, m.Hero, null);
            CheckPowerDamage(mage, 2 * powerMultiplier);

            new ReplaceHeroPower(Cards.FromId("EDR_851p")).Process(mage, m, m.Hero, null);
            m.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
            CheckPowerDamage(mage, 2 * powerMultiplier, targeted: false);
            Core2026Proof.Check(m.BoardZone.CountInteractable(x => x.Card.Id == "EDR_851t") == 2,
                "Blessing of the Wisp still summons two Wisps at Imbue 2");

            m.Opponent.Hero.Damage = 0;
            Play(mage, m, "CS2_029", m.Opponent.Hero);
            int spellMultiplier = powerMultiplier * (atiesh ? 2 : 1);
            Core2026Proof.Check(m.Opponent.Hero.Damage == 6 * spellMultiplier,
                $"Fireball spell multiplier {spellMultiplier} (Velen {velen}, Atiesh {atiesh})");
        }
        Console.WriteLine("PASS Fireblast, Voidform, Blessing of the Wisp and Fireball with Velen, Atiesh and both");
    }

    private static void CheckPowerDamage(Game game, int expected, bool targeted = true)
    {
        var owner = game.CurrentPlayer;
        var victim = owner.Opponent.Hero;
        owner.Hero.HeroPower.IsExhausted = false;
        owner.UsedMana = 0;
        int before = victim.Damage;
        Core2026Proof.Check(game.Process(HeroPowerTask.Any(owner, targeted ? victim : null)),
            $"{owner.Hero.HeroPower.Card.Id} hero power use accepted");
        int damage = victim.Damage - before;
        Core2026Proof.Check(damage == expected, $"{owner.Hero.HeroPower.Card.Id} dealt {damage}, expected {expected}");
    }
}
