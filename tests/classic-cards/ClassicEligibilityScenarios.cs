using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void InactiveTriggers()
    {
        foreach (var (id, otherId) in new[]
        {
            ("CS2_235", "CS2_120"), ("CS2_237", "CS2_182"), ("EX1_001", "CS2_120"),
            ("EX1_007", "CS2_120"), ("EX1_258", "CS2_120"), ("EX1_399", "CS2_120"),
            ("EX1_402", "CS2_120"), ("EX1_531", "CS2_120"), ("EX1_559", "CS2_120"),
            ("EX1_595", "CS2_120"), ("EX1_604", "CS2_120"), ("NEW1_012", "CS2_120"),
            ("NEW1_020", "CS2_120"), ("tt_004", "CS2_120")
        })
        {
            Case("VAN_" + id + "-inactive-trigger", () =>
            {
                var p = Match().Player1;
                var listener = (Minion)Play(p, id);
                int attack = listener.AttackDamage, health = listener.Health;
                var bystander = (Minion)Play(p, otherId);
                Check(listener.AttackDamage == attack && listener.Health == health && p.HandZone.Count == 0 &&
                    p.Hero.Armor == 0 && bystander.Health == bystander.Card.Health,
                    "ordinary minion play activated an unrelated trigger");
            });
        }

        foreach (var id in new[] { "EX1_132", "EX1_136", "EX1_287", "EX1_289", "EX1_295",
            "EX1_379", "EX1_533", "EX1_594", "EX1_609", "EX1_610", "tt_010" })
        {
            Case("VAN_" + id + "-inactive-secret", () =>
            {
                var g = Match();
                var p = g.Player1;
                Play(p, id);
                Play(p, "CS2_008", p.Opponent.Hero);
                End(g);
                var friend = Summon(p, "CS2_182");
                var enemy = Summon(p.Opponent, "CS2_120");
                Check(p.SecretZone.Count == 1 && friend.Damage == 0 && enemy.Damage == 0 &&
                    enemy.Health == enemy.Card.Health && p.Hero.Armor == 0 && p.Hero.Damage == 0 &&
                    p.Opponent.Hero.Damage == 1, "own spell or a plain summon triggered the secret");
            });
        }

    }

    private static void ResourceBoundaries()
    {
        Case("VAN_EX1_349-hand-parity", () =>
        {
            foreach (int opposingCards in new[] { 0, 1, 4 })
            {
                var p = Match().Player1;
                Generic.DrawCard(p, Cards.FromId("VAN_CS2_120"));
                for (int i = 0; i < opposingCards; i++) Generic.DrawCard(p.Opponent, Cards.FromId("VAN_CS2_120"));
                int before = p.DeckZone.Count;
                Play(p, "EX1_349");
                int draws = Math.Max(0, opposingCards - 1);
                Check(p.Opponent.HandZone.Count == opposingCards && p.HandZone.Count == 1 + draws &&
                    p.DeckZone.Count == before - draws, "only the caster draws up to the opposing hand size");
            }
        });

        Case("VAN_EX1_410-armor-damage", () =>
        {
            foreach (int armor in new[] { 0, 3 })
            {
                var p = Match().Player1;
                p.Hero.Armor = armor;
                var m = Summon(p.Opponent, "CS2_200");
                Play(p, "EX1_410", m);
                Check(m.Damage == armor && p.Hero.Armor == armor, "damage equals current armor without consuming it");
            }
        });

        Case("VAN_EX1_392-friendly-damage", () =>
        {
            foreach (bool damaged in new[] { false, true })
            {
                var p = Match().Player1;
                var m = Summon(p, "CS2_182");
                Summon(p.Opponent, "CS2_182").Damage = 1;
                p.Hero.Damage = m.Damage = damaged ? 1 : 0;
                Play(p, "EX1_392");
                Check(p.HandZone.Count == (damaged ? 2 : 0), "one card per damaged friendly hero or minion");
            }
        });

        Case("VAN_EX1_058-neighbors", () =>
        {
            var p = Match().Player1;
            var outside = Summon(p, "CS2_120");
            var adjacent = Summon(p, "CS2_120");
            var enemy = Summon(p.Opponent, "CS2_120");
            var sunfury = (Minion)Play(p, "EX1_058");
            Check(!outside.HasTaunt && adjacent.HasTaunt && !sunfury.HasTaunt && !enemy.HasTaunt, "only adjacent minions gain Taunt");
        });

        Case("VAN_NEW1_022-taunt-cost", () =>
        {
            var p = Match().Player1;
            var corsair = Generic.DrawCard(p, Cards.FromId("VAN_NEW1_022"));
            Check(corsair.Cost == 4, "unarmed cost");
            Play(p, "CS2_106");
            Check(corsair.Cost == 1, "discount per weapon attack");
            Check(p.Game.Process(PlayCardTask.Any(p, corsair)) && ((Minion)corsair).HasTaunt, "discounted Taunt minion");
        });

    }

    private static void ChoiceAndAuraBoundaries()
    {
        Case("VAN_DS1_184-three-choices", () =>
        {
            foreach (int pick in new[] { 0, 1, 2 })
            {
                var p = Match().Player1;
                var top = p.DeckZone.Reverse().Take(3).ToArray();
                var remaining = p.DeckZone.Take(p.DeckZone.Count - 3).ToArray();
                Play(p, "DS1_184");
                Check(p.Choice.Choices.SequenceEqual(top.Select(c => c.Id)), "offered the top three in order");
                Check(p.Game.Process(ChooseTask.Pick(p, top[pick].Id)), "choice rejected");
                Check(p.HandZone.Single() == top[pick] && p.DeckZone.SequenceEqual(remaining) &&
                    top.Where(c => c != top[pick]).All(c => c.Zone.Type == Zone.SETASIDE || c.Zone.Type == Zone.GRAVEYARD),
                    "selected entity drawn, discarded alternatives absent from the remaining deck");
            }
        });

        Case("VAN_EX1_246-frog", () =>
        {
            var p = Match().Player1;
            var target = Summon(p.Opponent, "CS2_200");
            Play(p, "EX1_246", target);
            var frog = p.Opponent.BoardZone.Single();
            Check(frog.Card.Id == "hexfrog" && frog.HasTaunt && frog.AttackDamage == 0 && frog.Health == 1 &&
                !p.Opponent.BoardZone.Any(m => m.Card.Id == "VAN_CS2_200"), "only the transformed 0/1 Taunt Frog remains");
        });

        Case("VAN_NEW1_031-companions", () =>
        {
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 32; seed++)
            {
                var p = Match(seed: seed).Player1;
                Play(p, "NEW1_031");
                var m = p.BoardZone.Single();
                Check(m.Card.IsRace(Race.BEAST) && m.Card.Id.StartsWith("VAN_", StringComparison.Ordinal), "Classic companion identity");
                seen.Add(m.Card.Id);
                switch (m.Card.Id)
                {
                    case "VAN_NEW1_032": Check(m.AttackDamage == 4 && m.Health == 4 && m.HasTaunt, "Misha"); break;
                    case "VAN_NEW1_034": Check(m.AttackDamage == 4 && m.Health == 2 && m.HasCharge, "Huffer"); break;
                    case "VAN_NEW1_033":
                        var friend = Summon(p, "CS2_120");
                        Check(m.AttackDamage == 2 && m.Health == 4 && friend.AttackDamage == friend.Card.ATK + 1, "Leokk"); break;
                    default: throw new InvalidOperationException(m.Card.Id);
                }
            }
            Check(seen.Count == 3, "all three companions sampled on fixed seeds");
        });

        Case("VAN_EX1_586-all-minions", () =>
        {
            var p = Match().Player1;
            var giant = Generic.DrawCard(p, Cards.FromId("VAN_EX1_586"));
            Check(giant.Cost == 10, "empty boards");
            Summon(p, "CS2_182");
            Summon(p.Opponent, "CS2_182");
            Check(giant.Cost == 8, "one discount for each side");
        });

        Case("VAN_EX1_616-both-hands", () =>
        {
            var p = Match().Player1;
            var views = new[] { p, p.Opponent }.Select(owner => (
                minion: Generic.DrawCard(owner, Cards.FromId("VAN_CS2_120")),
                spell: Generic.DrawCard(owner, Cards.FromId("VAN_CS2_008")))).ToArray();
            var wraith = (Minion)Play(p, "EX1_616");
            Check(views.All(v => v.minion.Cost == v.minion.Card.Cost + 1 && v.spell.Cost == v.spell.Card.Cost),
                "only minions in both hands cost one more");
            wraith.Silence();
            p.Game.DeathProcessingAndAuraUpdate();
            Check(views.All(v => v.minion.Cost == v.minion.Card.Cost), "aura ends");
        });

        Case("VAN_EX1_584-adjacent-spellpower", () =>
        {
            var p = Match().Player1;
            var outside = Summon(p, "CS2_120");
            var adjacent = Summon(p, "CS2_120");
            var enemy = Summon(p.Opponent, "CS2_120");
            var mage = (Minion)Play(p, "EX1_584");
            Check(outside.SpellPower == 0 && adjacent.SpellPower == 1 && enemy.SpellPower == 0 && mage.SpellPower == 0 &&
                p.CurrentSpellPower == 1, "only occupied adjacent spaces receive spell power");
        });

        Case("VAN_NEW1_037-other-friendly", () =>
        {
            var g = Match();
            var p = g.Player1;
            var smith = (Minion)Play(p, "NEW1_037");
            var enemy = Summon(p.Opponent, "CS2_120");
            End(g);
            End(g);
            Check(smith.AttackDamage == smith.Card.ATK && enemy.AttackDamage == enemy.Card.ATK, "no eligible friendly");
            var friend = Summon(p, "CS2_120");
            End(g);
            Check(friend.AttackDamage == friend.Card.ATK + 1 && smith.AttackDamage == smith.Card.ATK, "other friendly gains one attack");
            End(g);
            Check(friend.AttackDamage == friend.Card.ATK + 1, "no increase on opposing turn");
        });

        Case("VAN_EX1_575-own-turn", () =>
        {
            var g = Match();
            var p = g.Player1;
            var top = p.DeckZone.TopCard;
            Play(p, "EX1_575");
            End(g);
            Check(p.HandZone.Count == 1 && p.HandZone.Contains(top), "one card at end of friendly turn");
            int remaining = p.DeckZone.Count;
            End(g);
            Check(p.DeckZone.Count == remaining - 1 && p.HandZone.Count == 2, "only normal start draw after opposing end");
        });

        Case("VAN_EX1_591-heal-conversion", () =>
        {
            var g = Match(CardClass.PRIEST);
            var p = g.Player1;
            p.Hero.Damage = 2;
            var priest = (Minion)Play(p, "EX1_591");
            Play(p, "CS2_089", p.Hero);
            Check(p.Hero.Damage == 8, "six healing converted to six damage");
            p.UsedMana = 0;
            Check(g.Process(HeroPowerTask.Any(p, p.Opponent.Hero)) && p.Opponent.Hero.Damage == 2, "hero power converts");
            priest.Silence();
            g.DeathProcessingAndAuraUpdate();
            Play(p, "CS2_089", p.Hero);
            Check(p.Hero.Damage == 2, "healing restored after aura ends");
        });

    }

    private static void PlainSummons()
    {
        foreach (var id in new[] { "CS2_226", "DS1_070", "EX1_002", "EX1_014", "EX1_019", "EX1_043",
            "EX1_050", "EX1_058", "EX1_059", "EX1_085", "EX1_091", "EX1_304", "EX1_306", "EX1_362",
            "EX1_382", "EX1_561", "EX1_564", "EX1_584", "EX1_590", "NEW1_018", "NEW1_029", "NEW1_041" })
        {
            Case("VAN_" + id + "-plain-summon", () =>
            {
                var p = Match().Player1;
                var friend = Summon(p, "CS2_120");
                var shield = Summon(p.Opponent, "EX1_008");
                var taunt = Summon(p.Opponent, "CS2_065");
                Summon(p.Opponent, "CS2_182");
                Summon(p.Opponent, "CS2_120");
                var held = Generic.DrawCard(p, Cards.FromId("VAN_CS2_008"));
                var opposingSpell = Generic.DrawCard(p.Opponent, Cards.FromId("VAN_CS2_008"));
                var m = Summon(p, id);
                Check(p.Opponent.BoardZone.Count == 4 && p.BoardZone.Count == 2 &&
                    p.BoardZone.Contains(friend) && friend.AttackDamage == friend.Card.ATK &&
                    friend.Health == friend.Card.Health && !friend.HasTaunt && !friend.HasDivineShield &&
                    shield.HasDivineShield && taunt.HasTaunt && p.HandZone.Single() == held &&
                    p.Opponent.HandZone.Single() == opposingSpell && opposingSpell.Cost == opposingSpell.Card.Cost &&
                    m.AttackDamage == m.Card.ATK && m.Health == m.Card.Health && p.Hero.Damage == 0 &&
                    p.Opponent.Hero.Damage == 0 && p.CurrentSpellPower == 0,
                    "summoning this minion did not activate its Battlecry");
            });
        }

    }

    private static void ZoneAndTimingBoundaries()
    {
        Case("VAN_NEW1_004-both-owners", () =>
        {
            var p = Match().Player1;
            var friendly = Summon(p, "CS2_120");
            var opposing = Summon(p.Opponent, "CS2_182");
            Play(p, "NEW1_004");
            Check(p.BoardZone.Count == 0 && p.Opponent.BoardZone.Count == 0 &&
                p.HandZone.Single().Card == friendly.Card && p.Opponent.HandZone.Single().Card == opposing.Card,
                "both owners receive their original card identities");
        });

        Case("VAN_EX1_619-individual-health", () =>
        {
            var p = Match().Player1;
            var friendly = Summon(p, "CS2_120");
            var opposing = Summon(p.Opponent, "CS2_182");
            Play(p, "EX1_619");
            Check(friendly.Health == 1 && opposing.Health == 1 && p.Hero.Damage == 0 &&
                p.Opponent.Hero.Damage == 0, "all minion health becomes one");
        });

        Case("VAN_NEW1_019-qualifying-summon", () =>
        {
            var g = Match();
            var p = g.Player1;
            Play(p, "NEW1_019");
            Check(p.Opponent.Hero.Damage == 0, "juggler does not trigger on self");
            Play(p, "CS2_120");
            Check(p.Opponent.Hero.Damage == 1, "one damage to sole enemy");
            End(g);
            Play(p.Opponent, "CS2_120");
            Check(p.Opponent.Hero.Damage == 1 && p.Opponent.BoardZone.Single().Damage == 0,
                "opposing summon does not trigger juggler");
        });

        Case("VAN_NEW1_021-controller-start", () =>
        {
            var g = Match();
            var p = g.Player1;
            var doomsayer = (Minion)Play(p, "NEW1_021");
            var friendly = Summon(p, "CS2_120");
            var opposing = Summon(p.Opponent, "CS2_182");
            End(g);
            Check(p.BoardZone.Count == 2 && p.Opponent.BoardZone.Count == 1, "opposing start is inactive");
            End(g);
            Check(p.BoardZone.Count == 0 && p.Opponent.BoardZone.Count == 0 &&
                new[] { doomsayer, friendly, opposing }.All(m => m.Zone.Type == Zone.GRAVEYARD), "all minions destroyed on owner start");
        });

        Case("VAN_CS2_053-discounted-draw", () =>
        {
            var p = Match().Player1;
            var top = p.DeckZone.TopCard;
            var held = Generic.DrawCard(p, Cards.FromId("VAN_CS2_200"));
            Play(p, "CS2_053");
            Check(p.HandZone.Contains(top) && top.Cost == Math.Max(0, top.Card.Cost - 3) && held.Cost == held.Card.Cost,
                "discount applies only to the card drawn");
        });

        Case("VAN_EX1_363-attacker", () =>
        {
            var p = Match().Player1;
            var attacker = Summon(p, "CS2_120");
            var other = Summon(p, "CS2_182");
            attacker.IsExhausted = other.IsExhausted = false;
            Play(p, "EX1_363", attacker);
            var top = p.DeckZone.TopCard;
            Check(p.Game.Process(MinionAttackTask.Any(p, other, p.Opponent.Hero)) && p.HandZone.Count == 0, "other attack");
            Check(p.Game.Process(MinionAttackTask.Any(p, attacker, p.Opponent.Hero)) && p.HandZone.Single() == top,
                "enchanted attacker draws one");
        });

    }

    private static void EligibleMinionTargets()
    {
        var rules = new (string id, Func<Minion, Controller, bool> eligible)[]
        {
            ("CS2_108", (m, p) => m.Controller != p && m.Damage > 0),
            ("CS2_234", (m, p) => m.AttackDamage <= 3),
            ("EX1_002", (m, p) => m.Controller != p && m.HasTaunt),
            ("EX1_091", (m, p) => m.Controller != p && m.AttackDamage <= 2),
            ("DS1_070", (m, p) => m.Controller == p && m.IsRace(Race.BEAST)),
            ("CS2_045", (m, p) => m.Controller == p),
            ("CS1_113", (m, p) => m.Controller != p),
            ("EX1_019", (m, p) => m.Controller == p),
            ("EX1_302", (m, p) => true),
            ("EX1_303", (m, p) => m.Controller == p),
            ("EX1_316", (m, p) => m.Controller == p),
            ("EX1_362", (m, p) => m.Controller == p),
            ("EX1_382", (m, p) => m.Controller != p),
            ("EX1_581", (m, p) => m.Controller != p),
            ("NEW1_017", (m, p) => m.IsRace(Race.MURLOC))
        };
        foreach (var (id, eligible) in rules)
        {
            Case("VAN_" + id + "-legal-targets", () =>
            {
                var p = Match().Player1;
                var all = new List<Minion>();
                foreach (var owner in new[] { p, p.Opponent })
                {
                    var taunt = Summon(owner, "CS2_065");
                    var damaged = Summon(owner, "CS2_182");
                    damaged.Damage = 1;
                    all.AddRange(new[] { taunt, damaged, Summon(owner, "CS2_120"), Summon(owner, "EX1_509") });
                }
                var card = Generic.DrawCard(p, Cards.FromId("VAN_" + id));
                var offered = p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD &&
                    t.Source == card && t.Target is Minion).Select(t => t.Target.Id).ToHashSet();
                var expected = all.Where(m => eligible(m, p)).Select(m => m.Id).ToHashSet();
                Check(expected.Count > 0 && offered.SetEquals(expected), "offered targets disagree with printed restriction");
            });
        }
    }
}
