using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

public static class RavenTrlDalProof
{
    [GroupProof("raven-trl-dal")]
    public static void Run()
    {
        var failures = new List<Exception>();
        foreach (Action proof in new Action[]
        {
            Definitions, SpellDiscounts, Prelate, PrelateDeckCapacity, Malacrass, Dragonhawk, Sulthraze, MastersCallAndBeastmaster,
            Wartbringer, Announcer, Shellfighter, Revenge, ShadequillAndJeweler, UnsleepingSoul, ConjurersCalling,
            Crystalsong, Lucentbark, RapidFire, NineLives, Hagatha, Rhyssa, Batterhead, Resurrection, Lazul, Duel, Tempest
        })
        {
            try { proof(); }
            catch (Exception failure) { failures.Add(new Exception(proof.Method.Name, failure)); }
        }
        if (failures.Count != 0) throw new AggregateException(failures);
        Console.WriteLine("PASS 28 Rastakhan's Rumble and Rise of Shadows card proofs");
    }

    private static void Check(bool condition, string message) => Core2026Proof.Check(condition, message);

    private static void Definitions()
    {
        // Printed stats and main token IDs from the Violet Hold facts.
        var expected = new (string Id, int Cost, int Attack, int Health)[]
        {
            ("TRL_300", 25, 7, 5), ("TRL_306", 2, 1, 3), ("TRL_318", 8, 5, 5),
            ("TRL_319", 2, 0, 3), ("TRL_325", 6, 4, 0), ("TRL_339", 3, 0, 0),
            ("TRL_405", 3, 3, 4), ("TRL_408", 12, 7, 8), ("TRL_522", 1, 2, 1),
            ("TRL_532", 5, 6, 5), ("TRL_535", 5, 3, 8), ("TRL_566", 2, 0, 0),
            ("DAL_040", 4, 4, 7), ("DAL_065", 4, 0, 0), ("DAL_081", 3, 3, 4),
            ("DAL_177", 4, 0, 0), ("DAL_352", 2, 0, 0), ("DAL_357", 8, 4, 8),
            ("DAL_373", 1, 0, 0), ("DAL_377", 3, 0, 0), ("DAL_431", 7, 5, 5),
            ("DAL_573", 3, 4, 3), ("DAL_592", 8, 3, 12), ("DAL_721", 7, 6, 8),
            ("DAL_724", 9, 0, 0), ("DAL_729", 3, 3, 2), ("DAL_731", 5, 0, 0),
            ("DAL_742", 8, 6, 6), ("DAL_177ts", 4, 0, 0), ("DAL_357t", 11, 0, 1),
            ("DAL_373ts", 1, 0, 0), ("DAL_431t", 5, 5, 5)
        };
        var facts = CardFacts.Embedded.Cards.ToDictionary(row => row.Id, StringComparer.Ordinal);
        foreach (var (id, cost, attack, health) in expected)
        {
            var card = Cards.FromId(id);
            var fact = CardLoader.Build(facts[id], overlay: false);
            string expectedText = id == "DAL_721"
                ? "[x]At the end of your turn,\nresurrect another friendly\nUndead minion."
                : fact.Text;
            Check(card.Implemented && card.AssetId == fact.AssetId && card.Name == fact.Name && card.Text == expectedText
                && card.Cost == cost && card.ATK == attack && card.Health == health,
                $"{id} implementation, Violet Hold text and printed stats");
        }
        foreach (string id in new[] { "TRL_319e", "TRL_405e", "DAL_081e", "DAL_742e" })
        {
            var fact = CardLoader.Build(facts[id], overlay: false);
            var card = Cards.FromId(id);
            Check(card.AssetId == fact.AssetId && card.Text == fact.Text, $"{id} Violet Hold attachment text");
        }
        Check(Cards.FromId("TRL_325")[GameTag.DURABILITY] == 4, "Sul'thraze has four durability");
        Check(Cards.FromId("DAL_177")[GameTag.TWINSPELL_COPY] == Cards.FromId("DAL_177ts").AssetId
            && Cards.FromId("DAL_373")[GameTag.TWINSPELL_COPY] == Cards.FromId("DAL_373ts").AssetId,
            "both Twinspells link to their Violet Hold printing");
    }

    private static Game NewGame(CardClass hero = CardClass.MAGE, int seed = 12)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = hero, Player2HeroClass = CardClass.MAGE, History = true,
            FormatType = FormatType.FT_WILD,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList()
        });
        game.StartGame();
        ClearHand(game.Player1);
        ClearHand(game.Player2);
        return game;
    }

    private static void ClearHand(Controller player)
    {
        foreach (var card in player.HandZone.ToArray())
            player.SetasideZone.Add(player.HandZone.Remove(card));
    }

    private static IPlayable PutInDeck(Controller p, string id) => Entity.FromCard(p, Cards.FromId(id), zone: p.DeckZone);

    private static void ClearDeck(Controller p)
    {
        foreach (var card in p.DeckZone.ToArray())
            p.SetasideZone.Add(p.DeckZone.Remove(card));
    }

    private static void Choose(Game game, Controller p, string id)
    {
        int selected = p.Choice.Choices.Single(choice => game.IdEntityDic[choice].Card.Id == id);
        var decision = game.GetPendingDecisions().Single(view => view.ControllerId == p.Id);
        Check(game.TryAnswer(new DecisionAnswer(decision.Id, decision.ControllerId, new[] { selected }), out var error),
            $"choose {id}: {error}");
    }

    private static string[] Offers(Controller p) =>
        p.Choice.Choices.Select(id => p.Game.IdEntityDic[id].Card.Id).ToArray();

    private static bool HasAttack(Controller p, ICharacter attacker, ICharacter target) =>
        p.Options().Any(option => option.Target?.Id == target.Id
            && (attacker is Hero ? option.PlayerTaskType == PlayerTaskType.HERO_ATTACK
                : option.PlayerTaskType == PlayerTaskType.MINION_ATTACK && option.Source?.Id == attacker.Id));

    private static void Swing(Game g, ICharacter attacker, ICharacter target)
    {
        Check(HasAttack(attacker.Controller, attacker, target), $"{attacker.Card.Id} can attack {target.Card.Id}");
        var action = attacker.Controller.Options().Single(option => option.Target?.Id == target.Id
            && (attacker is Hero ? option.PlayerTaskType == PlayerTaskType.HERO_ATTACK
                : option.PlayerTaskType == PlayerTaskType.MINION_ATTACK && option.Source?.Id == attacker.Id));
        Check(g.Process(action), "legal attack resolves");
    }

    private static void SpellDiscounts()
    {
        var g = NewGame();
        var p = g.CurrentPlayer;
        var tiger = (Minion)Add(p, "TRL_300");
        var horror = (Minion)Add(p, "TRL_408");
        Check(tiger.HasDivineShield && tiger.HasLifeSteal && tiger.IsRush && horror.HasTaunt
            && tiger.Cost == 25 && horror.Cost == 12, "Shirvallah and Grave Horror start at printed keywords and costs");
        Play(g, p, "GAME_005");
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Check(tiger.Cost == 21 && horror.Cost == 10, "zero-mana spells count only for Grave Horror");
        Check(Add(p, "TRL_300").Cost == 21 && Add(p, "TRL_408").Cost == 10, "copies entering hand read earlier payments and casts");
        AutoPlayRules.Play(Entity.FromCard(p, Cards.FromId("GAME_005")), tiger);
        Check(tiger.Cost == 21 && horror.Cost == 9, "an effect cast reduces Grave Horror without spending mana");
        End(g);
        Play(g, p.Opponent, "EX1_287");
        End(g);
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Check(tiger.Cost == 17 && horror.Cost == 9, "a countered spell still spends mana but never completes a cast");
    }

    private static void Prelate()
    {
        var g = NewGame();
        var p = g.CurrentPlayer;
        var prelate = (Minion)Play(g, p, "TRL_306");
        Play(g, p, "CS2_092", prelate);
        Play(g, p, "EX1_158");
        prelate.Damage = 2;
        Kill(g, prelate);
        var shuffled = (Minion)p.DeckZone.Single(card => card.Card.Id == prelate.Card.Id);
        Check(shuffled.Id != prelate.Id && shuffled.AttackDamage == 5 && shuffled.Health == 7, "Prelate shuffles the enchanted undamaged copy");
        Check(p.BoardZone.Count(m => m.Card.Id == "EX1_158t") == 1, "Prelate's first death summons a Treant");
        var returned = (Minion)Generic.Draw(p, shuffled);
        PlayEntity(g, p, returned);
        Kill(g, returned);
        var shuffledAgain = (Minion)p.DeckZone.Single(card => card.Card.Id == prelate.Card.Id);
        Check(shuffledAgain.AttackDamage == 5 && shuffledAgain.Health == 7, "Prelate retains its stat buff through a second death");
        Check(p.BoardZone.Count(m => m.Card.Id == "EX1_158t") == 2, "Prelate's second death summons another Treant");

        var third = (Minion)Generic.Draw(p, shuffledAgain);
        PlayEntity(g, p, third);
        Play(g, p, "EX1_363", third);
        Kill(g, third);
        var blessed = p.DeckZone.Single(card => card.Card.Id == "TRL_306");
        Generic.Draw(p, blessed);
        foreach (var (copy, summon) in new[]
        {
            (g.CloneExact(history: true), false),
            (Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools), false),
            (g.CloneExact(history: true), true)
        })
        {
            var owner = copy.Player1;
            var replayed = (Minion)copy.IdEntityDic[blessed.Id];
            var blessing = replayed.AppliedEnchantments.Single(e => e.Card.Id == "EX1_363e");
            Check(blessing.ActivatedTrigger == null, "Prelate's retained Blessing is inactive in hand");
            if (summon)
            {
                owner.HandZone.Remove(replayed);
                Generic.SummonBlock(copy, replayed, -1, owner.Hero);
            }
            else PlayEntity(copy, owner, replayed);
            int hand = owner.HandZone.Count;
            int deck = owner.DeckZone.Count;
            Attack(copy, replayed, owner.Opponent.Hero);
            Check(owner.HandZone.Count == hand + 1 && owner.DeckZone.Count == deck - 1,
                "Prelate's retained Blessing draws exactly one card on attack after board entry");
        }
    }

    private static void PrelateDeckCapacity()
    {
        foreach (int count in new[] { 60, DeckZone.DeckMaximumCapcity })
        {
            var g = NewGame();
            var p = g.CurrentPlayer;
            while (p.DeckZone.Count < count)
                Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);

            var prelate = (Minion)Play(g, p, "TRL_306");
            bool full = p.DeckZone.IsFull;
            Kill(g, prelate);
            Check(prelate.Zone == p.GraveyardZone && p.DeckZone.Count == count + (full ? 0 : 1)
                && p.DeckZone.Count(card => card.Card.Id == prelate.Card.Id) == (full ? 0 : 1),
                $"Prelate resolves with {count} cards and respects deck capacity");
            Check(g.HistoryFacts.Query.Shuffles().Count() == (full ? 0 : 1), "only successful Prelate insertion records a shuffle");
        }
    }

    private static void Malacrass()
    {
        var deck = new[] { "TRL_318", "CS2_231", "CS2_182", "CS2_172", "EX1_008", "CS2_120", "CS2_029", "EX1_277" }
            .Select(Cards.FromId).ToList();
        var g = new Game(new GameConfig
        {
            RandomSeed = 17, StartPlayer = 1, Shuffle = false, SkipMulligan = false, History = true,
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck.ToList(), Player2Deck = deck.ToList()
        });
        g.StartGame();
        var p = g.Player2;
        var tossed = p.HandZone.First(card => card.Card.Id != "TRL_318" && card.Card.Id != "GAME_005");
        var keeps = p.Choice.Choices.Where(id => id != tossed.Id).ToList();
        Check(g.Process(ChooseTask.Mulligan(g.Player1, g.Player1.Choice.Choices.ToList())), "first seat keeps");
        Check(g.Process(ChooseTask.Mulligan(p, keeps)), "Malacrass mulligans a card");
        g.MainBegin();
        Check(p.OpeningHand.Count == 4 && p.OpeningHand.All(card => card.Id != tossed.Card.Id && card.Id != "GAME_005"),
            "Malacrass recorded four post-mulligan definitions without the Coin");
        End(g);
        var expected = p.OpeningHand.Where(card => card.Id != "TRL_318").Select(card => card.Id).ToArray();
        foreach (var copy in new[] { g.CloneExact(history: true), Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools) })
        {
            var owner = copy.Player2;
            ClearHand(owner);
            Play(copy, owner, "TRL_318");
            Check(owner.HandZone.Select(card => card.Card.Id).SequenceEqual(expected),
                "Malacrass copies the recorded opening in order after clone and snapshot");
        }
    }

    private static void Dragonhawk()
    {
        var g = NewGame();
        var p = g.CurrentPlayer;
        var spirit = (Minion)Play(g, p, "TRL_319");
        Check(spirit.HasStealth, "Dragonhawk enters stealthed");
        var targets = Enumerable.Range(0, 4).Select(_ => Summon(p.Opponent, "CS2_182")).ToArray();
        Check(g.Process(HeroPowerTask.Any(p, targets[1])), "Fireblast with Dragonhawk resolves");
        Check(targets.Select(minion => minion.Damage).SequenceEqual(new[] { 1, 1, 1, 0 }), "Dragonhawk adds the immediate neighbors only");
        End(g);
        Check(spirit.HasStealth, "Dragonhawk stays hidden on the enemy turn");
        End(g);
        Check(!spirit.HasStealth, "Dragonhawk loses opening Stealth on the next friendly turn");
    }

    private static void Sulthraze()
    {
        var g = NewGame(CardClass.WARRIOR);
        var p = g.CurrentPlayer;
        var small = Summon(p.Opponent, "CS2_231");
        var exact = Summon(p.Opponent, "CS2_182");
        exact.Health = 4;
        Play(g, p, "TRL_325");
        Swing(g, p.Hero, small);
        Check(p.Hero.ExtraAttacksThisTurn == 1, "Sul'thraze awards an additional attack on overkill");
        Swing(g, p.Hero, exact);
        Check(!HasAttack(p, p.Hero, p.Opponent.Hero) && p.Hero.Weapon.Durability == 2,
            "Sul'thraze spends durability and exact lethal grants no further swing");
    }

    private static void MastersCallAndBeastmaster()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.CurrentPlayer;
        ClearDeck(p);
        var beasts = new[] { "CS2_120", "CS2_125", "EX1_531" }.Select(id => PutInDeck(p, id)).ToArray();
        var spell = PutInDeck(p, "GAME_005");
        Play(g, p, "TRL_405");
        var generated = (Minion)Add(p, beasts[0].Card.Id);
        Play(g, p, "TRL_339");
        Check(p.Choice == null && p.DeckZone.Single() == spell && beasts.All(card => card.Zone == p.HandZone),
            "Master's Call draws all three distinct Beasts from their original deck entities");
        Check(beasts.OfType<Minion>().All(beast => beast.AttackDamage == beast.Card.ATK + 2 && beast.Health == beast.Card.Health + 2)
            && generated.AttackDamage == generated.Card.ATK, "Beastmaster buffs drawn Beasts and skips generated hand entries");
        ClearHand(p);
        var offeredPool = new[] { "CS2_182", "CS2_231", "CS2_172", "EX1_008", "CS2_179" }.Select(id => PutInDeck(p, id)).ToArray();
        Play(g, p, "TRL_339");
        var options = Offers(p);
        Check(options.Length == 3 && options.Distinct().Count() == 3 && offeredPool.All(card => card.Zone == p.DeckZone),
            "Master's Call offers exactly three and leaves unchosen minions in the deck");
        var picked = offeredPool.Single(card => card.Card.Id == options[1]);
        Choose(g, p, picked.Card.Id);
        Check(p.HandZone.Single() == picked && p.DeckZone.Count == 5, "Master's Call draws the selected original only");
    }

    private static void Wartbringer()
    {
        var g = NewGame(CardClass.SHAMAN);
        var p = g.CurrentPlayer;
        var dormant = Add(p, "TRL_522");
        p.BaseMana = 10;
        Check(!PoweredUp.IsMet(dormant) && !dormant.ValidPlayTargets.Any(), "Wartbringer offers no target before two spells");
        PlayEntity(g, p, dormant);
        Play(g, p, "GAME_005");
        var ready = Add(p, "TRL_522");
        Check(!PoweredUp.IsMet(ready), "Wartbringer waits for a second spell");
        Play(g, p, "GAME_005");
        Check(PoweredUp.IsMet(ready) && !ready.IsValidPlayTarget(null), "Wartbringer is powered up and requires a legal target");
        PlayEntity(g, p, ready, p.Opponent.Hero);
        Check(p.Opponent.Hero.Damage == 2, "Wartbringer deals two to the selected target");
        End(g);
        End(g);
        Check(!PoweredUp.IsMet(Add(p, "TRL_522")), "Wartbringer uses this turn's plays");
    }

    private static void Announcer()
    {
        int redirected = 0;
        for (int seed = 1; seed <= 20; seed++)
        {
            var g = NewGame(seed: seed);
            var p = g.CurrentPlayer;
            var attacker = Summon(p, "CS2_182");
            var announcer = Summon(p.Opponent, "TRL_532");
            End(g);
            End(g);
            Swing(g, attacker, announcer);
            if (p.Opponent.Hero.Damage == 4)
            {
                redirected++;
                Check(announcer.Damage == 0 && attacker.Damage == 0, "Announcer redirects damage and retaliation");
            }
            else Check(announcer.Damage == 4 && attacker.IsDead, "an unredirected attack hits Announcer normally");
        }
        Check(redirected > 0 && redirected < 20, "Announcer exercises both seeded outcomes");
    }

    private static void Shellfighter()
    {
        foreach (bool attacking in new[] { true, false })
        foreach (bool shield in new[] { true, false })
        {
            var combat = NewGame();
            var active = combat.CurrentPlayer;
            var water = Summon(attacking ? active : active.Opponent, "CS2_033");
            var yeti = Summon(water.Controller.Opponent, "CS2_182");
            var guard = Summon(yeti.Controller, "TRL_535");
            guard.HasDivineShield = shield;
            Core2026Proof.Attack(combat, attacking ? water : yeti, attacking ? yeti : water);
            Check(yeti.Damage == 0 && !yeti.IsFrozen && guard.Damage == (shield ? 0 : 3)
                && !guard.HasDivineShield && guard.IsFrozen == !shield,
                "Water Elemental freezes only the damaged Shellfighter on attack or retaliation");
        }

        var g = NewGame();
        var p = g.CurrentPlayer;
        var shielded = Summon(p.Opponent, "EX1_008");
        var first = Summon(p.Opponent, "TRL_535");
        var second = Summon(p.Opponent, "TRL_535");
        var far = Summon(p.Opponent, "CS2_182");
        Play(g, p, "CS2_029", shielded);
        Check(shielded.HasDivineShield && shielded.Damage == 0 && first.Damage == 0 && second.Damage == 6,
            "Shellfighters chain once apiece and redirect before the original Divine Shield");
        Play(g, p, "CS2_029", far);
        Check(second.Damage == 6 && first.Damage == 6 && far.Damage == 0,
            "the next hit chains through the living Shellfighters");
        first.Silence();
        Play(g, p, "CS2_029", shielded);
        Check(!shielded.HasDivineShield && first.Damage == 6, "silenced Shellfighter no longer intercepts");
    }

    private static void Revenge()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.CurrentPlayer;
        Kill(g, Summon(p, "CS2_120"));
        End(g);
        End(g);
        Kill(g, Summon(p, "CS2_125"));
        Kill(g, Summon(p, "CS2_125"));
        Kill(g, Summon(p, "CS2_182"));
        Kill(g, Summon(p.Opponent, "CS2_120"));
        Play(g, p, "TRL_566");
        Check(p.BoardZone.Count == 2 && p.BoardZone.All(minion => minion.Card.Id == "CS2_125"),
            "Revenge summons both friendly Beast deaths from this turn only");
    }

    private static void ShadequillAndJeweler()
    {
        var g = NewGame();
        var p = g.CurrentPlayer;
        p.Hero.Damage = p.Opponent.Hero.Damage = 7;
        Kill(g, (Minion)Play(g, p, "DAL_040"));
        Check(p.Hero.Damage == 7 && p.Opponent.Hero.Damage == 2, "Shadequill heals the enemy hero");
        Play(g, p, "DAL_081");
        End(g);
        var fireball = Add(p.Opponent, "CS2_029");
        Check(!fireball.IsValidPlayTarget(p.Hero) && !p.Opponent.Hero.HeroPower.IsValidPlayTarget(p.Hero),
            "Spellward Jeweler blocks spells and Hero Powers through the enemy turn");
        End(g);
        Check(fireball.IsValidPlayTarget(p.Hero) && p.Opponent.Hero.HeroPower.IsValidPlayTarget(p.Hero),
            "Spellward Jeweler expires at the start of the next friendly turn");
    }

    private static void UnsleepingSoul()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.CurrentPlayer;
        var minion = Summon(p, "EX1_008");
        var right = Summon(p, "CS2_182");
        Play(g, p, "CS2_092", minion);
        Play(g, p, "DAL_065", minion);
        var copies = p.BoardZone.Where(card => card.Card.Id == "EX1_008").ToArray();
        Check(copies.Length == 2 && copies.All(copy => !copy.HasDivineShield && copy.AttackDamage == 1)
            && copies[0] == minion && copies[1].ZonePosition + 1 == right.ZonePosition,
            "Unsleeping Soul removes enchantments and shield, then copies the silenced body in place");
    }

    private static void ConjurersCalling()
    {
        var g = NewGame();
        var p = g.CurrentPlayer;
        var left = Summon(p.Opponent, "CS2_231");
        var target = Summon(p.Opponent, "CS2_182");
        var right = Summon(p.Opponent, "CS2_172");
        Play(g, p, "DAL_177", target);
        Check(target.Zone == p.Opponent.GraveyardZone && p.BoardZone.Count == 0
            && p.Opponent.BoardZone.Count == 4 && left.ZonePosition == 0 && right.ZonePosition == 3
            && p.Opponent.BoardZone.Skip(1).Take(2).All(minion => minion.Card.Cost == target.Card.Cost),
            "Conjurer's Calling replaces an enemy minion on its controller's board in its original gap");
        var twin = p.HandZone.Single();
        Check(twin.Card.Id == "DAL_177ts" && twin.Cost == 4, "Conjurer's Calling creates the four-mana Twinspell copy");
        PlayEntity(g, p, twin, p.Opponent.BoardZone[1]);
        Check(p.HandZone.IsEmpty && p.Opponent.BoardZone.Count == 5, "the second Conjurer's Calling does not twin again");

        var egg = Summon(p.Opponent, "FP1_007");
        Summon(p.Opponent, "CS2_231");
        Play(g, p, "DAL_177", egg);
        Check(p.Opponent.BoardZone.Count == 7 && p.Opponent.BoardZone.Any(minion => minion.Card.Id == "FP1_007t"),
            "Conjurer's Calling resolves the target's Deathrattle before filling any remaining spaces");
    }

    private static void Crystalsong()
    {
        var g = NewGame(CardClass.DRUID);
        var p = g.CurrentPlayer;
        Add(p, "GAME_005");
        Play(g, p, "DAL_352");
        Check(p.Choice == null && p.HandZone.OfType<Minion>().Count() == 3
            && p.HandZone.OfType<Minion>().All(minion => CardClassRules.IsClassCard(minion.Card, CardClass.DRUID)),
            "Crystalsong gives three Druid minions when holding only spells");
        Play(g, p, "DAL_352");
        var options = Offers(p);
        Check(options.Length == 3 && options.All(id => CardClassRules.IsClassCard(Cards.FromId(id), CardClass.DRUID)),
            "Crystalsong opens a three-way choice when holding a minion");
        Choose(g, p, options[0]);
        Check(p.HandZone.OfType<Minion>().Count() == 4, "Crystalsong keeps one chosen minion in the normal branch");
    }

    private static void Lucentbark()
    {
        var g = NewGame(CardClass.DRUID);
        var p = g.CurrentPlayer;
        Kill(g, (Minion)Play(g, p, "DAL_357"));
        var spirit = p.BoardZone.Single();
        Check(spirit.Card.Id == "DAL_357t" && spirit.Untouchable, "Lucentbark becomes an untouchable spirit token");
        p.Hero.Damage = 4;
        p.Opponent.Hero.Damage = 5;
        p.Opponent.Hero.TakeHeal(p.Opponent.Hero, 5);
        p.Hero.TakeHeal(p.Hero, 8);
        Check(spirit.Card.Id == "DAL_357t", "Lucentbark ignores opposing heals and overheal");
        var patient = Summon(p, "CS2_182");
        patient.Damage = 1;
        patient.TakeHeal(p.Hero, 1);
        Check(p.BoardZone[0].Card.Id == "DAL_357" && p.BoardZone[0].HasTaunt && p.BoardZone[0].Health == 8,
            "a further point of friendly restoration awakens Lucentbark at full health");
    }

    private static void RapidFire()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.CurrentPlayer;
        Summon(p, "CS2_142");
        Play(g, p, "DAL_373", p.Opponent.Hero);
        var copy = p.HandZone.Single();
        Check(copy.Card.Id == "DAL_373ts" && p.Opponent.Hero.Damage == 2, "Rapid Fire scales with Spell Damage and adds the copy");
        PlayEntity(g, p, copy, p.Opponent.Hero);
        Check(p.HandZone.IsEmpty && p.Opponent.Hero.Damage == 4, "the Rapid Fire copy scales and does not twin again");
    }

    private static void NineLives()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.CurrentPlayer;
        var spell = Add(p, "DAL_377");
        p.BaseMana = 10;
        Kill(g, Summon(p, "CS2_182"));
        Kill(g, Summon(p.Opponent, "FP1_007"));
        Check(!p.Options().Any(option => option.Source?.Id == spell.Id), "Nine Lives needs a friendly Deathrattle death");
        var egg = Summon(p, "FP1_007");
        egg.Silence();
        Kill(g, egg);
        PlayEntity(g, p, spell);
        Check(Offers(p).SequenceEqual(new[] { "FP1_007" }), "Nine Lives discovers a minion with a printed Deathrattle after a silenced death");
        Choose(g, p, "FP1_007");
        Check(p.HandZone.Single().Card.Id == "FP1_007" && p.BoardZone.Single().Card.Id == "FP1_007t",
            "Nine Lives adds the chosen card and triggers its Deathrattle immediately");
    }

    private static void Hagatha()
    {
        for (int seed = 1; seed < 100; seed++)
        {
            var g = NewGame(CardClass.SHAMAN, seed);
            var p = g.CurrentPlayer;
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, "DAL_431");
            Check(p.HandZone.Single().Card.Id == "DAL_431t" && Offers(p).Length == 3,
                "Hagatha adds Horror before the first spell choice");
            string first = Offers(p).FirstOrDefault(id => Cards.FromId(id).Name is "Frost Shock" or "Lava Burst" or "Lightning Bolt" or "Crackle");
            if (first == null) continue;
            Choose(g, p, first);
            Check(Offers(p).All(id => Cards.FromId(id).TargetingType == TargetingType.None),
                "Hagatha's second Discover excludes targets after selecting a targeted spell");
            string second = Offers(p).FirstOrDefault(id => Cards.FromId(id).Name is "Totemic Might" or "Bloodlust" or "Feral Spirit" or "Totemic Surge" or "Lightning Storm");
            if (second == null) continue;
            var restored = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            p = restored.CurrentPlayer;
            Choose(restored, p, second);
            var horror = p.HandZone.Single();
            var target = (Minion)restored.IdEntityDic[enemy.Id];
            Check(horror.IsValidPlayTarget(target), "Horror exposes the learned target");
            var learned = PayloadRules.Entries(horror);
            Check(learned.Select(e => e.Card.Id).SequenceEqual(new[] { first, second })
                && horror[GameTag.TAG_SCRIPT_DATA_NUM_1] == learned[0].Id
                && horror[GameTag.TAG_SCRIPT_DATA_NUM_2] == learned[1].Id
                && horror[GameTag.TAG_SCRIPT_DATA_ENT_1] == learned[0].Id,
                "Horror names both spells and its targeted spell across a mid-Discover snapshot");
            var copy = Generic.Copy(p, horror, horror, Zone.HAND);
            var copied = PayloadRules.Entries(copy);
            Check(copied.Length == 2 && !copied.Intersect(learned).Any()
                && copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == copied[0].Id
                && copy[GameTag.TAG_SCRIPT_DATA_NUM_2] == copied[1].Id
                && copy[GameTag.TAG_SCRIPT_DATA_ENT_1] == copied[0].Id,
                "a copied Horror references its own spell entities");
            PlayEntity(restored, p, horror, target);
            var casts = restored.HistoryFacts.Query.Casts().Where(cast => cast.Outcome == HistoryCastOutcome.Completed)
                .Select(cast => restored.IdEntityDic[cast.EntityId].Card.Id).ToArray();
            Check(casts.TakeLast(2).SequenceEqual(new[] { first, second }) && target.Damage > 0,
                "Horror restores both payloads through a snapshot and casts them in order at the selected target");
            return;
        }
        throw new Exception("No deterministic Hagatha fixture found for a targeted damage spell and a non-targeted spell");
    }

    private static void Rhyssa()
    {
        var kodoGame = NewGame(CardClass.PALADIN);
        var owner = kodoGame.CurrentPlayer;
        Summon(owner, "DAL_573");
        var yeti = Summon(owner, "CS2_182");
        var kodo = Play(kodoGame, owner, "CFM_800");
        End(kodoGame);
        Kill(kodoGame, yeti);
        Check(owner.HandZone.Count == 1 && owner.HandZone[0].Card.Id == yeti.Card.Id
            && owner.HandZone[0].Id != yeti.Id && yeti.Zone == owner.GraveyardZone && kodo.Zone == owner.GraveyardZone,
            "Getaway Kodo returns one copy under Rhyssa");

        foreach (int rhyssas in new[] { 0, 1, 2 })
        {
            var g = NewGame(CardClass.PALADIN);
            var p = g.CurrentPlayer;
            var friendly = Summon(p, "CS2_182");
            for (int i = 0; i < rhyssas; i++) Summon(p, "DAL_573");
            var secret = Play(g, p, "DAL_570");
            End(g);
            Play(g, p.Opponent, "GAME_005");
            Check(friendly.Health == 5 + (rhyssas == 0 ? 2 : 4) && secret.Zone == p.GraveyardZone
                && p.GraveyardZone.Count(card => card.Id == secret.Id) == 1,
                "Rhyssa repeats a triggered Secret once, even with multiple Rhyssas, and consumes it once");
        }
    }

    private static void Batterhead()
    {
        var g = NewGame();
        var p = g.CurrentPlayer;
        var weak = Summon(p.Opponent, "CS2_231");
        var second = Summon(p.Opponent, "CS2_172");
        var sturdy = Summon(p.Opponent, "CS2_182");
        var batterhead = (Minion)Play(g, p, "DAL_592");
        Check(!HasAttack(p, batterhead, p.Opponent.Hero), "Batterhead has Rush on its first turn");
        Swing(g, batterhead, weak);
        Swing(g, batterhead, second);
        Swing(g, batterhead, sturdy);
        Check(!HasAttack(p, batterhead, sturdy) && sturdy.Health == 2, "Batterhead chains kills and stops after a survivor");
    }

    private static void Resurrection()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.CurrentPlayer;
        Kill(g, Summon(p, "CORE_EX1_012"));
        Kill(g, Summon(p.Opponent, "CS2_182"));
        var catrina = (Minion)Play(g, p, "DAL_721");
        End(g);
        Check(p.BoardZone.Count == 2 && p.BoardZone.Any(minion => minion.Card.Id == "CORE_EX1_012"),
            "Catrina revives another friendly Undead minion at the end of her owner's turn");
        End(g);
        Kill(g, p.BoardZone.Single(minion => minion != catrina));
        Kill(g, Summon(p, "CS2_172"));
        Kill(g, Summon(p, "CS2_179"));
        Play(g, p, "DAL_724");
        Check(p.BoardZone.Count == 4 && p.BoardZone.All(minion => minion.Card.Id != "CS2_182"),
            "Mass Resurrection summons three friendly death entries");
    }

    private static void Lazul()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.CurrentPlayer;
        Play(g, p, "DAL_729");
        Check(p.Choice == null && p.HandZone.IsEmpty, "Lazul has no choice against an empty hand");
        var originals = new[] { "CS2_182", "CS2_231", "CS2_029", "CS2_120" }.Select(id => Add(p.Opponent, id)).ToArray();
        Play(g, p, "DAL_729");
        var offers = Offers(p);
        Check(offers.Length == 3 && offers.All(id => originals.Any(card => card.Card.Id == id)),
            "Lazul offers three cards from the opponent's current hand");
        Choose(g, p, offers[1]);
        Check(p.HandZone.Single().Card.Id == offers[1] && originals.All(card => card.Zone == p.Opponent.HandZone),
            "Lazul gives a copy and the opponent keeps their cards");
    }

    private static void Duel()
    {
        var g = NewGame(CardClass.PALADIN);
        var p = g.CurrentPlayer;
        ClearDeck(p);
        ClearDeck(p.Opponent);
        var friendly = (Minion)PutInDeck(p, "CS2_182");
        var enemy = (Minion)PutInDeck(p.Opponent, "CS2_172");
        PutInDeck(p, "GAME_005");
        Play(g, p, "DAL_731");
        Check(friendly.Zone == p.BoardZone && friendly.Health == 2 && friendly.NumAttacksThisTurn == 0
            && enemy.Zone == p.Opponent.GraveyardZone && p.DeckZone.Single().Card.Id == "GAME_005",
            "Duel summons original deck minions and forces combat without using a normal attack");
        ClearDeck(p);
        var alone = PutInDeck(p, "CS2_182");
        Play(g, p, "DAL_731");
        Check(alone.Zone == p.BoardZone && ((Minion)alone).Health == 5, "Duel summons the available side without combat if the other deck has no minion");
    }

    private static void Tempest()
    {
        var g = NewGame(CardClass.SHAMAN);
        var p = g.CurrentPlayer;
        var windfury = Summon(p, "EX1_021");
        var plain = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "EX1_021");
        End(g);
        End(g);
        Swing(g, windfury, p.Opponent.Hero);
        Swing(g, windfury, p.Opponent.Hero);
        Check(!HasAttack(p, windfury, p.Opponent.Hero), "ordinary Windfury permits two attacks");
        var tempest = (Minion)Play(g, p, "DAL_742");
        Check(windfury[GameTag.MEGA_WINDFURY] > 0 && enemy[GameTag.MEGA_WINDFURY] == 0
            && plain[GameTag.MEGA_WINDFURY] == 0, "Tempest upgrades friendly Windfury only");
        Swing(g, windfury, p.Opponent.Hero);
        Swing(g, windfury, p.Opponent.Hero);
        Check(!HasAttack(p, windfury, p.Opponent.Hero), "Mega-Windfury caps attacks at four");
        plain.HasWindfury = true;
        g.DeathProcessingAndAuraUpdate();
        Check(plain[GameTag.MEGA_WINDFURY] > 0, "Tempest responds to gained Windfury");
        plain.HasWindfury = false;
        g.DeathProcessingAndAuraUpdate();
        Check(plain[GameTag.MEGA_WINDFURY] == 0, "Tempest removes the upgrade when Windfury is lost");
        Kill(g, tempest);
        Check(windfury[GameTag.MEGA_WINDFURY] == 0 && windfury.HasWindfury, "Tempest removes its upgrade on death");
    }
}
