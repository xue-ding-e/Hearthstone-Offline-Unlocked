using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-adapt")]
    internal static void VerifyWildAdapt()
    {
        foreach (string id in new[] { "UNG_002", "UNG_925" })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id });
            var owner = game.Player1;
            var source = (Minion)owner.HandZone.Single(c => c.Card.Id == id);
            PlayCard(game, owner, source);
            PickAdapt(game, source.Id);
            if (id == "UNG_002")
            {
                var restored = Game.LoadSnapshot(game.SaveSnapshot());
                PickAdapt(restored, source.Id);
                Check(restored.Player1.Choice == null, "snapshot restores the second choice exactly once");
                PickAdapt(game, source.Id);
            }
            Check(owner.Choice == null && !game.HistoryFacts.Query.Casts().Any(), "Adapt steps conclude without spell casts");
            Console.WriteLine($"PASS M7 mechanic {id}: exact number of successive Adapt choices and chosen enchantments");
        }

        var noVictim = HeroFight("GILA_600h", p1Hand: new[] { "UNG_047" });
        var pterrordax = (Minion)noVictim.Player1.HandZone.Single(c => c.Card.Id == "UNG_047");
        PlayCard(noVictim, noVictim.Player1, pterrordax);
        Check(noVictim.Player1.Choice == null, "Pterrordax cannot Adapt without destroying a friendly minion");

        var sacrifice = HeroFight("GILA_600h", p1Hand: new[] { "UNG_047" }, startingBoard: new[] { "UNG_076" });
        var trainer = sacrifice.Player1;
        var eggnapper = trainer.BoardZone.Single();
        pterrordax = (Minion)trainer.HandZone.Single(c => c.Card.Id == "UNG_047");
        PlayCard(sacrifice, trainer, pterrordax, eggnapper);
        Check(eggnapper.Zone == trainer.GraveyardZone && trainer.BoardZone.Count(m => m.Card.Id == "UNG_076t1") == 2,
            "Eggnapper dies and its Deathrattle settles before the first Adapt");
        PickAdapt(sacrifice, pterrordax.Id);
        PickAdapt(sacrifice, pterrordax.Id);
        Check(trainer.Choice == null, "exactly two choices follow the sacrifice");
        Console.WriteLine("PASS M7 mechanic UNG_047 UNG_076 UNG_076t1: sacrifice is required, Raptors enter first, and two Adapts follow");

        var beastFight = HeroFight("GILA_400h", p1Hand: new[] { "UNG_915" }, startingBoard: new[] { "CS2_171", "CS2_182" },
            p2Board: new[] { "CS2_171" });
        var hunter = beastFight.Player1;
        var beast = hunter.BoardZone.Single(c => c.Card.Id == "CS2_171");
        var razormaw = hunter.HandZone.Single(c => c.Card.Id == "UNG_915");
        GiveMana(hunter);
        Check(PlayOptions(razormaw).All(t => t.Target?.Id == beast.Id), "Razormaw only offers the other friendly Beast");
        PlayCard(beastFight, hunter, razormaw, beast);
        PickAdapt(beastFight, beast.Id);
        Console.WriteLine("PASS M7 mechanic UNG_915: selected friendly Beast gains the enchantment; enemy Beast and non-Beast controls");

        var flight = HeroFight("GILA_400h", startingBoard: new[] { "UNG_075", "UNG_075" }, p2Board: new[] { "CS2_171" });
        hunter = flight.Player1;
        var opponent = flight.Player2;
        var first = hunter.BoardZone[0];
        var second = hunter.BoardZone[1];
        first.IsExhausted = second.IsExhausted = false;
        Check(flight.Process(MinionAttackTask.Any(hunter, first, opponent.BoardZone.Single())) && hunter.Choice == null,
            "a minion attack does not Adapt the Fledgling");
        Check(flight.Process(MinionAttackTask.Any(hunter, second, opponent.Hero)), "enemy hero attack succeeds");
        PickAdapt(flight, second.Id);
        Console.WriteLine("PASS M7 mechanic UNG_075: attacking a hero Adapts just that Fledgling, with minion-attack control");

        VerifyAdaptOptions();
    }

    private static void VerifyAdaptOptions()
    {
        var untested = new Dictionary<string, Func<Minion, bool>> {
            ["UNG_999t2"] = m => m.HasDeathrattle,
            ["UNG_999t3"] = m => m.AttackDamage == 5 && m.Health == 3,
            ["UNG_999t4"] = m => m.AttackDamage == 2 && m.Health == 6,
            ["UNG_999t5"] = m => m[GameTag.CANT_BE_TARGETED_BY_SPELLS] == 1 && m[GameTag.CANT_BE_TARGETED_BY_HERO_POWERS] == 1,
            ["UNG_999t6"] = m => m.HasTaunt,
            ["UNG_999t7"] = m => m.HasWindfury,
            ["UNG_999t8"] = m => m.HasDivineShield,
            ["UNG_999t10"] = m => m.HasStealth,
            ["UNG_999t13"] = m => m.Poisonous,
            ["UNG_999t14"] = m => m.AttackDamage == 3 && m.Health == 4,
        };
        for (int seed = 1; seed <= 40 && untested.Count != 0; seed++)
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "UNG_915" }, startingBoard: new[] { "CS2_120" }, seed: seed);
            var owner = game.Player1;
            var beast = owner.BoardZone.Single();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_915"), beast);
            var offered = owner.Choice.Choices.Select(id => game.IdEntityDic[id]).FirstOrDefault(c => untested.ContainsKey(c.Card.Id));
            if (offered == null) continue;
            string id = offered.Card.Id;
            PickAdapt(game, beast.Id, offered.Id);
            Check(untested[id](beast), "the chosen Adapt applies its printed effect: " + id);
            if (id == "UNG_999t2")
            {
                beast.Destroy();
                game.DeathProcessingAndAuraUpdate();
                Check(owner.BoardZone.Count(m => m.Card.Id == "UNG_999t2t1" && m.AttackDamage == 1 && m.Health == 1) == 2,
                    "Living Spores summons both 1/1 Plants after death");
                Console.WriteLine("PASS M7 mechanic UNG_999t2t1: two exact Plants from Living Spores' Deathrattle");
            }
            Console.WriteLine($"PASS M7 mechanic {id} {id}e: seeded offer and its printed effect on the targeted Beast");
            untested.Remove(id);
        }
        Check(untested.Count == 0, "all ten fixed Adapt choices tested: " + string.Join(", ", untested.Keys));
    }

    private static void PickAdapt(Game game, int target, int? selected = null)
    {
        var owner = game.Player1;
        var choice = owner.Choice;
        Check(choice != null && choice.ChoiceAction == ChoiceAction.ADAPT && choice.EntityStack.SequenceEqual(new[] { target }),
            "the Adapt targets the intended minion actor");
        var options = choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        Check(options.Length == 3 && options.Select(c => c.Card.Id).Distinct().Count() == 3 &&
            options.All(c => c.Card.Id.StartsWith("UNG_999t")), "three distinct fixed Adapt effects are offered");
        var minion = (Minion)game.IdEntityDic[target];
        int before = minion.AppliedEnchantments?.Count ?? 0;
        var chosen = selected.HasValue ? options.Single(c => c.Id == selected.Value) : options[0];
        Check(game.Process(ChooseTask.Pick(owner, chosen.Id)), "the selected Adapt resolves");
        Check(minion.AppliedEnchantments?.Count == before + 1 &&
            minion.AppliedEnchantments.Any(e => e.Card.Id == chosen.Card.Id + "e"), "only the chosen enchantment is attached");
    }
}
