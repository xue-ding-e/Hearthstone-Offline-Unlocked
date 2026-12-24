using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class DungeonRunCardRegressions
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, message);

    [GroupProof("stone-sentinel")]
    internal static void StoneSentinel()
    {
        foreach (bool previousTurn in new[] { false, true })
        {
            var game = DungeonRunRound1Proof.Fight("LOOTA_BOSS_19h");
            var player = game.Player1;
            var elemental = Play(game, player, "UNG_809");
            if (previousTurn) { End(game); End(game); }
            var sentinel = Play(game, player, "UNG_208");
            var summons = player.BoardZone.Where(m => m.Id != elemental.Id && m.Id != sentinel.Id).ToArray();
            Check(summons.Length == (previousTurn ? 2 : 0) && summons.All(m =>
                m.Card.Id == "UNG_208t" && m.AttackDamage == 2 && m.Health == 3 && m.HasTaunt),
                "#475 Stone Sentinel expected " + (previousTurn ? "two 2/3 Taunt Rock Elementals" : "no summons")
                + ", got [" + string.Join(", ", summons.Select(m => m.Card.Id)) + "]");
        }
        Console.WriteLine("PASS #475 Stone Sentinel: prior-turn gate and two 2/3 Taunt Rock Elementals");
    }

    [GroupProof("fatespinner-choices")]
    internal static void Fatespinner()
    {
        foreach (string choice in new[] { "ICC_047a", "ICC_047b" })
        {
            var game = DungeonRunRound1Proof.Fight("LOOTA_BOSS_19h");
            var player = game.Player1;
            var friendly = Summon(player, "CS2_182");
            var enemy = Summon(player.Opponent, "CS2_182");
            var spinner = Add(player, "ICC_047");
            player.BaseMana = 10;
            int branch = Array.FindIndex(spinner.ChooseOnePlayables, option => option.Card.Id == choice) + 1;
            Check(branch > 0, "#476 Fatespinner offers " + choice);
            var play = player.Options().First(t => t.Source?.Id == spinner.Id && t.ChooseOne == branch);
            Check(game.Process(play), "#476 Fatespinner accepts " + choice);
            Check(new[] { friendly, enemy }.All(m => m.AttackDamage == 4 && m.Health == 5),
                "#476 the selected Deathrattle waits until Fatespinner dies");
            Kill(game, (Minion)game.IdEntityDic[spinner.Id]);
            bool growth = choice == "ICC_047a";
            Check(new[] { friendly, enemy }.All(m => m.AttackDamage == (growth ? 6 : 4)
                && m.Damage == (growth ? 0 : 3) && m.Health == (growth ? 7 : 2)),
                "#476 Fatespinner resolves the printed Deathrattle of " + choice + " on both boards");
        }
        Console.WriteLine("PASS #476 Fatespinner: Growth gives +2/+2 and Decay deals 3 to both boards");
    }

    [GroupProof("rummaging-kobold-dungeon-run")]
    internal static void RummagingKobold()
    {
        var game = new Game(new GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.HUNTER, Player2HeroCard = Cards.FromId("LOOTA_BOSS_19h"),
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_120"), 15).ToList(),
            SkipMulligan = true, SkipCoin = true, History = true, RandomSeed = 11,
        });
        game.StartGame();
        var player = game.Player1;
        var broken = new List<Weapon>();
        foreach (string id in new[] { "EX1_536", "GVG_043" })
        {
            var weapon = (Weapon)Play(game, player, id);
            Check(player.Hero.Weapon == weapon, "#477 Hunter equipped " + id);
            while (player.Hero.Weapon == weapon)
            {
                var attack = player.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK
                    && t.Target?.Id == player.Opponent.Hero.Id);
                Check(game.Process(attack), "#477 Hunter attacked with " + id);
                End(game);
                End(game);
            }
            Check(weapon.Durability == 0 && weapon.Zone == player.GraveyardZone && weapon.ToBeDestroyed,
                "#477 the exhausted weapon is a destroyed friendly weapon");
            broken.Add(weapon);
        }
        foreach (var position in new[] { game, Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            player = position.Player1;
            Play(position, player, "LOOT_389");
            var recovered = player.HandZone.OfType<Weapon>().Single();
            Check(broken.Any(w => w.Card.Id == recovered.Card.Id && w.Id != recovered.Id)
                && recovered.Durability == recovered.Card[GameTag.DURABILITY],
                "#477 Rummaging Kobold recovers one broken weapon at full durability");
        }
        Console.WriteLine("PASS #477 Rummaging Kobold: two Hunter weapons broken in combat, one recovered in live engine state and after reload");
    }

    [GroupProof("millhouse-brawl-dungeon-run")]
    internal static void MillhouseBrawl()
    {
        var game = DungeonRunRound1Proof.Fight("LOOTA_BOSS_19h", hand: new[] { "EX1_407", "CFM_653" });
        var player = game.Player1;
        var brawl = player.HandZone.Single(c => c.Card.Id == "EX1_407");
        var hiredGun = player.HandZone.Single(c => c.Card.Id == "CFM_653");
        End(game);
        Play(game, game.Player2, "NEW1_029");
        End(game);
        player.BaseMana = 3;
        Check(brawl.Cost == 0 && player.Options().All(t => t.Source?.Id != brawl.Id),
            "#482 discount applies but Brawl still needs two minions");
        var hire = player.Options().Single(t => t.Source?.Id == hiredGun.Id);
        Check(game.Process(hire) && player.RemainingMana == 0, "#482 Hired Gun spends the remaining mana");
        Check(player.BoardZone.CountInteractable() + player.Opponent.BoardZone.CountInteractable() == 2,
            "#482 Hired Gun and Millhouse satisfy the two-minion requirement");

        foreach (var position in new[] { game, Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            var caster = position.Player1;
            var spell = (IPlayable)position.IdEntityDic[brawl.Id];
            var options = caster.Options();
            var option = options.SingleOrDefault(t => t.Source?.Id == spell.Id);
            Check(spell.Cost == 0 && CostRules.Quote(caster, spell).Amount == 0 && option != null,
                "#482 Brawl is offered at zero mana after the board reaches two minions");
            var packet = PowerOptionsBuilder.AllOptions(position, options);
            Check(packet.PowerOptionList.Any(o => o.MainOption?.EntityId == spell.Id
                && (o.MainOption.Targets?.Count ?? 0) == 0), "#482 transport option offers untargeted Brawl");
            int paid = caster.UsedMana;
            Check(position.Process(option) && caster.UsedMana == paid && spell.Zone == caster.GraveyardZone
                && caster.BoardZone.CountInteractable() + caster.Opponent.BoardZone.CountInteractable() == 1,
                "#482 Brawl resolves for free against Gutmook and leaves one survivor");
        }
        Console.WriteLine("PASS #482 Millhouse/Brawl: one-minion gate, Hired Gun unlock, zero-mana play against Gutmook and after reload");
    }
}
