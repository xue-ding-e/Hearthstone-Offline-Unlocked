using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class WildGreatestHitsProof
{
    internal static void Run()
    {
        RenathalAndReno();
        OddAndEvenHeroPowers();
        Guff();
        Benedictus();
        Astalor();
        BrannAstalor();
        Darkglare();
        CopiedRenoPowers();
        DeathKnightCards();
        DemonHunterCards();
        HeroCardMechanics();
        Console.WriteLine("PASS Wild Greatest Hits gameplay, exact clone and snapshot restore");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Wild Greatest Hits: " + message);

    private static Game NewGame(CardClass heroClass, List<Card> deck = null)
    {
        var game = new Game(new GameConfig {
            RandomSeed = 31, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Logging = false, History = true, FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            EnableCorpses = heroClass == CardClass.DEATHKNIGHT,
            Player1HeroClass = heroClass, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck ?? Deck("CS2_182"), Player2Deck = Deck("CS2_182")
        });
        game.StartGame();
        return game;
    }

    private static List<Card> Deck(string filler, params string[] specialCards) =>
        specialCards.Concat(Enumerable.Repeat(filler, 30 - specialCards.Length)).Select(Cards.FromId).ToList();

    private static void Play(Game game, IPlayable card, ICharacter target = null)
    {
        var task = card.Controller.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && t.Source?.Id == card.Id && t.Target?.Id == target?.Id);
        Check(task != null && game.Process(task), "legal play of " + card.Card.Id);
    }

    private static IPlayable Held(Controller player, string id) => player.HandZone.Single(card => card.Card.Id == id);

    private static void SameState(Game original, Game copy, string label)
    {
        Check(Canonical.State(original) == Canonical.State(copy), label + " canonical state");
        Check(original.Random.CaptureState().Equals(copy.Random.CaptureState()), label + " RNG");
    }

    private static void Replay(Game game, string label, Action<Game> scenario)
    {
        var snapshot = game.SaveSnapshot();
        var restored = Game.LoadSnapshot(snapshot);
        Check(snapshot.SequenceEqual(restored.SaveSnapshot()), label + " snapshot byte round trip");
        var clone = game.CloneExact(history: true);
        SameState(game, clone, label + " clone");
        SameState(game, restored, label + " restore");

        var continuations = new List<string>();
        foreach (var copy in new[] { game, clone, restored })
        {
            // Exact clones start with a fresh PowerHistory log.
            int historyStart = copy.PowerHistory.Full.Count;
            scenario(copy);
            continuations.Add(string.Join("\n", copy.PowerHistory.Full.Skip(historyStart).Select(entry => Canonical.Value(entry))));
        }
        SameState(game, clone, label + " clone continuation");
        SameState(game, restored, label + " restore continuation");
        Check(continuations.Distinct().Count() == 1, label + " continuation history");
    }

    private static void RenathalAndReno()
    {
        // A singleton list lets the same submitted deck exercise both deckbuilding cards.
        var ids = new[] {
            "REV_018", "WW_0700", "CS2_119", "CS2_120", "CS2_121", "CS2_122", "CS2_124", "CS2_125",
            "CS2_127", "CS2_141", "CS2_142", "CS2_147", "CS2_150", "CS2_168", "CS2_171", "CS2_172",
            "CS2_179", "CS2_182", "CS2_186", "CS2_187", "CS2_189", "CS2_196", "CS2_197", "CS2_200",
            "CS2_201", "CS2_213", "CS2_221", "CS2_222", "CS2_226", "CS2_227", "CS2_231", "EX1_010",
            "EX1_011", "EX1_015", "EX1_019", "EX1_021", "EX1_023", "EX1_028", "EX1_032", "EX1_033"
        };
        var deck = new LocalDeck("Renathal Reno", "HERO_08", ids, wild: true).Build();
        Check(deck.Count == 40 && deck.Select(card => card.Identity).Distinct().Count() == 40
            && deck.All(card => Cards.IsFormatLegal(card, FormatType.FT_WILD)), "Renathal builds a legal 40-card singleton deck");
        var game = NewGame(CardClass.MAGE, deck);
        Replay(game, "Renathal opening", copy => {
            var p = copy.Player1;
            Check(p.Hero.BaseHealth == 40 && p.Hero.Health == 40 && p.DeckZone.Count + p.HandZone.Count == 40,
                "Renathal starts at 40 current and maximum Health with all 40 cards");
            Check(p.Opponent.Hero.BaseHealth == 30 && p.Opponent.Hero.Health == 30, "opponent starts at 30 Health");
        });

        var player = game.Player1;
        var renoInDeck = player.DeckZone.SingleOrDefault(card => card.Card.Id == "WW_0700");
        if (renoInDeck != null) Generic.Draw(player, renoInDeck);
        player.BaseMana = 10;
        var egg = Core2026Proof.Summon(player.Opponent, "FP1_007");
        var enemy = Core2026Proof.Summon(player.Opponent, "CS2_182");
        var dormant = Core2026Proof.Summon(player.Opponent, "CS2_182");
        dormant[GameTag.DORMANT] = 1;
        dormant[GameTag.UNTOUCHABLE] = 1;
        Core2026Proof.Summon(player, "CS2_182");
        Check(egg.HasDeathrattle, "Reno's removal target has a Deathrattle");
        // Even when both decks are singleton, a fair projection can retain only the actor's eligibility.
        var both = game.CloneExact();
        both.Player2.DeckCards.Clear();
        both.Player2.DeckCards.AddRange(deck);
        var view = FairBotState.Create(both, player.PlayerId, 73, DeckStyle.Control);
        var masked = view.FingerprintGame;
        Check(masked.Player1.DeckCards.Concat(masked.Player2.DeckCards).All(card => card == Unknown.UnknownCard)
            && !masked.Player2.StartedWithoutDuplicates, "fair Reno masks both lists and opposing singleton status");
        Check(masked.CloneForSimulation(42).Player1.StartedWithoutDuplicates,
            "own singleton status survives simulation cloning");
        var action = view.Actions.Single(a => a.Source == Held(player, "WW_0700").Id);
        Check(view.Apply(action).FingerprintGame.Player2.BoardZone.Single().Id == dormant.Id,
            "fair Reno simulation clears enemy minions despite redacted deck");
        // Snapshots require catalog definitions, so round-trip the captured fact before masking.
        both.Player1.PrepareFairDeckView(true);
        var restored = Game.LoadSnapshot(both.SaveSnapshot());
        restored.Player1.DeckCards[0] = restored.Player1.DeckCards[1];
        Check(restored.Player1.StartedWithoutDuplicates, "snapshot retains captured starting deck eligibility");
        both.Player1.PrepareFairDeckView(false);
        both.Player1.DeckCards[0] = both.Player1.DeckCards[1];
        var duplicates = FairBotState.Create(both, player.PlayerId, 73, DeckStyle.Control);
        Check(duplicates.Apply(action).FingerprintGame.Player2.BoardZone.Count == 3,
            "fair Reno simulation leaves the board intact for a duplicate starting deck");

        Replay(game, "highlander Reno", copy => {
            var p = copy.Player1;
            Play(copy, Held(p, "WW_0700"));
            Check(p.Hero.Card.Id == "WW_0700" && p.BoardZone.Count == 1, "Reno leaves friendly minions in play");
            Check(p.Opponent.BoardZone.Single().Id == dormant.Id, "Reno clears only interactable enemy minions without summoning the Egg's token");
            Check(copy.IdEntityDic[egg.Id][GameTag.ZONE] == (int)Zone.REMOVEDFROMGAME
                && copy.IdEntityDic[enemy.Id][GameTag.ZONE] == (int)Zone.REMOVEDFROMGAME,
                "Reno removes enemy minions from the game without killing them");
        });
    }

    private static void OddAndEvenHeroPowers()
    {
        foreach (var (heroClass, powerId) in new[] {
            (CardClass.DEMONHUNTER, "HERO_10bp2"), (CardClass.DEATHKNIGHT, "HERO_11bp2"),
            (CardClass.PALADIN, "AT_132_PALADIN")
        })
        {
            var game = NewGame(heroClass, Deck("CS2_189", "GIL_826"));
            game.Player1.BaseMana = 2;
            Replay(game, "Baku " + heroClass, copy => {
                var p = copy.Player1;
                Check(p.Hero.HeroPower.Card.Id == powerId, "Baku upgrades " + heroClass + " to " + powerId);
                Check(copy.Process(HeroPowerTask.Any(p)), powerId + " can be used");
                bool resolved = heroClass switch {
                    CardClass.DEMONHUNTER => p.Hero.AttackDamage == 2,
                    CardClass.DEATHKNIGHT => p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == "HERO_11bpt"
                        && p.BoardZone[0].AttackDamage == 2 && p.BoardZone[0].HasCharge,
                    _ => p.BoardZone.Count == 2 && p.BoardZone.All(minion => minion.Card.Id == "CS2_101t")
                };
                Check(resolved, powerId + " resolves its upgraded effect");
            });
        }

        var shaman = NewGame(CardClass.SHAMAN, Deck("CS2_182", "GIL_692"));
        Replay(shaman, "Genn opening", copy => {
            var p = copy.Player1;
            Check(p.Hero.HeroPower.Card.Id == "CS2_049" && p.Hero.HeroPower.Cost == 1, "Genn reduces Totemic Call to 1");
            Check(copy.Process(HeroPowerTask.Any(p)) && p.UsedMana == 1 && p.BoardZone.Count == 1
                && Cards.BasicTotems.Contains(p.BoardZone[0].Card), "Totemic Call summons a totem for 1 mana");
        });
    }

    private static void Guff()
    {
        var game = NewGame(CardClass.DRUID);
        var player = game.Player1;
        Check(player[GameTag.MAXRESOURCES] == 10, "starting mana cap is 10");
        player.BaseMana = 10;
        var empty = game.CloneExact();
        var druid = empty.Player1;
        foreach (var card in druid.DeckZone.ToArray()) druid.SetasideZone.Add(druid.DeckZone.Remove(card));
        druid.Hero.Fatigue = 3;
        Play(empty, Core2026Proof.Add(druid, "AV_205"));
        Check(druid.Hero.Fatigue == 4 && druid.Hero.Armor == 1 && druid.Hero.Health == 30,
            "Guff's draw takes 4 fatigue damage from the new hero's 5 Armor");

        var guff = Core2026Proof.Add(player, "AV_205");
        int cost = guff.Cost, hand = player.HandZone.Count, deck = player.DeckZone.Count;
        Play(game, guff);

        Replay(game, "Guff battlecry", copy => {
            var p = copy.Player1;
            var power = p.Hero.HeroPower;
            Check(p.Hero.Card.Id == "AV_205" && power.Card.Id == "AV_205p" && p[GameTag.MAXRESOURCES] == 20,
                "Guff equips Nurture and raises the mana cap to 20");
            Check(p.BaseMana == 11 && p.RemainingMana == 10 - cost, "Guff gains one empty Mana Crystal");
            Check(p.HandZone.Count == hand && p.DeckZone.Count == deck - 1, "Guff draws one card");
            Check(power.ChooseOnePlayables != null && power.ChooseOnePlayables.Select(branch => branch.Card.Id)
                .SequenceEqual(new[] { "AV_205a", "AV_205pb" }),
                "Nurture maps both Choose One branches");

            int mana = p.RemainingMana;
            Check(copy.Process(HeroPowerTask.Any(p, chooseOne: 1)), "use Nurture's Mana Crystal branch");
            Check(p.BaseMana == 12 && p.RemainingMana == mana - power.Cost && p.DeckZone.Count == deck - 1,
                "Nurture gains an empty Mana Crystal with no draw");

            Core2026Proof.End(copy);
            Core2026Proof.End(copy);
            int crystals = p.BaseMana, beforeDraw = p.DeckZone.Count, beforeHand = p.HandZone.Count;
            Check(copy.Process(HeroPowerTask.Any(p, chooseOne: 2)), "use Nurture's draw branch");
            Check(p.BaseMana == crystals && p.HandZone.Count == beforeHand + 1 && p.DeckZone.Count == beforeDraw - 1,
                "Nurture draws one card without changing the Mana Crystal count");
        });
    }

    private static void Darkglare()
    {
        var game = NewGame(CardClass.WARLOCK);
        var p = game.Player1;
        Core2026Proof.End(game);
        p.Hero.TakeDamage(p.Opponent.Hero, 2);
        Core2026Proof.End(game);
        p.BaseMana = 10;
        Play(game, Core2026Proof.Add(p, "BT_307"));
        Check(p.UsedMana == 3, "Darkglare ignores damage during the opponent's turn");

        game = NewGame(CardClass.DRUID);
        p = game.Player1;
        p.BaseMana = 10;
        p.Hero.TakeDamage(p.Hero, 2);
        Play(game, Core2026Proof.Add(p, "AV_205"));
        int mana = p.RemainingMana;
        Play(game, Core2026Proof.Add(p, "BT_307"));
        Check(p.RemainingMana == mana, "Darkglare refreshes 3 mana after damage to the previous hero this turn");
    }

    private static void Benedictus()
    {
        var game = NewGame(CardClass.PRIEST, Deck("CS2_182", "SW_448", "EX1_622", "CS2_234"));
        game.Player1.BaseMana = 2;
        Replay(game, "Benedictus opening", copy => {
            var p = copy.Player1;
            Check(p.Hero.HeroPower.Card.Id == "EX1_625t", "Benedictus equips Mind Spike with only Shadow spells");
            Check(copy.Process(HeroPowerTask.Any(p, p.Opponent.Hero)) && p.Opponent.Hero.Damage == 2,
                "Mind Spike deals 2 damage to its target");
        });

        var mixed = NewGame(CardClass.PRIEST, Deck("CS2_182", "SW_448", "EX1_622", "CS1_130"));
        Check(mixed.Player1.Hero.HeroPower.Card.Id == "CS1h_001", "a Holy spell prevents Benedictus from replacing the Hero Power");
    }

    private static void Astalor()
    {
        foreach (bool manathirst in new[] { false, true })
        {
            int belowThreshold = manathirst ? 0 : 1;
            var game = NewGame(CardClass.MAGE);
            var p = game.Player1;
            p.BaseMana = 5 - belowThreshold;
            Play(game, Core2026Proof.Add(p, "RLK_222"), manathirst ? p.Opponent.Hero : null);
            int bloodswornDamage = manathirst ? 2 : 0;
            Check(p.Opponent.Hero.Damage == bloodswornDamage, "Astalor Bloodsworn deals 2 only at Manathirst (5)");

            Replay(game, "Astalor chain, Manathirst " + manathirst, copy => {
                var player = copy.Player1;
                player.BaseMana = 8 - belowThreshold;
                player.UsedMana = 0;
                Play(copy, Held(player, "RLK_222t1"));
                Check(player.Hero.Armor == (manathirst ? 5 : 0), "Astalor the Protector gains 5 Armor only at Manathirst (8)");

                player.BaseMana = 10 - belowThreshold;
                player.UsedMana = 0;
                Play(copy, Held(player, "RLK_222t2"));
                Check(player.Opponent.Hero.Damage == bloodswornDamage + (manathirst ? 14 : 7),
                    "Astalor the Flamebringer deals 7 damage, doubled at Manathirst (10)");
            });
        }
    }

    private static void BrannAstalor()
    {
        var game = NewGame(CardClass.MAGE);
        var p = game.Player1;
        p.BaseMana = 10;
        Core2026Proof.Summon(p, "LOE_077");
        Play(game, Core2026Proof.Add(p, "RLK_222"), p.Opponent.Hero);
        var protectors = p.HandZone.Where(card => card.Card.Id == "RLK_222t1").ToArray();
        Check(protectors.Length == 2 && p.Opponent.Hero.Damage == 2,
            "Brann grants two Protectors but Bloodsworn deals 2 once");
        Play(game, protectors[0]);
        var finishers = p.HandZone.Where(card => card.Card.Id == "RLK_222t2").ToArray();
        Check(finishers.Length == 2 && p.Hero.Armor == 5,
            "Brann grants two Flamebringers but Protector gains 5 Armor once");
        p.UsedMana = 0;
        p.Opponent.Hero.Damage = 0;
        Play(game, finishers[0]);
        Check(p.Opponent.Hero.Damage == 28, "Brann repeats Flamebringer's upgraded 14-damage Battlecry");
    }

    private static void DeathKnightCards()
    {
        var game = NewGame(CardClass.DEATHKNIGHT);
        var player = game.Player1;
        player.BaseMana = 10;
        for (int i = 0; i < 3; i++)
            Core2026Proof.Kill(game, Core2026Proof.Summon(player, "CS2_231"));
        Check(CorpseRules.Available(player) == 3, "three friendly deaths generate three Corpses");
        var blood = Core2026Proof.Add(player, "RLK_051");
        int hand = player.HandZone.Count, deck = player.DeckZone.Count;
        Play(game, blood);

        Replay(game, "Vampiric Blood", copy => {
            var p = copy.Player1;
            Check(CorpseRules.Available(p) == 0 && p[GameTag.CORPSES_SPENT_THIS_GAME] == 3,
                "Vampiric Blood spends three Corpses");
            Check(p.Hero.BaseHealth == 40 && p.Hero.Health == 40, "Vampiric Blood grants 10 Health");
            Check(p.HandZone.Count == hand && p.DeckZone.Count == deck - 1, "Vampiric Blood draws one card");

            CorpseRules.Gain(p, 6);
            var friendly = Core2026Proof.Summon(p, "CS2_182");
            var enemy = Core2026Proof.Summon(p.Opponent, "CS2_182");
            Play(copy, Core2026Proof.Add(p, "RLK_035"));
            Check(p.BoardZone.Count == 0 && p.Opponent.BoardZone.Count == 0
                && friendly.Zone == p.GraveyardZone && enemy.Zone == p.Opponent.GraveyardZone,
                "Corpse Explosion clears both sides of the board");
            Check(p[GameTag.CORPSES_SPENT_THIS_GAME] == 8 && CorpseRules.Available(p) == 2,
                "Corpse Explosion spends five Corpses in five waves and stops when the board is clear");
        });

        var victim = Core2026Proof.Summon(player, "CS2_231");
        var quarter = (BoardObject)Core2026Proof.Add(player, "NX2_036");
        Play(game, quarter);
        Replay(game, "Construct Quarter ready", copy => {
            var p = copy.Player1;
            var location = (BoardObject)copy.IdEntityDic[quarter.Id];
            var target = copy.IdEntityDic[victim.Id];
            int durability = location.Durability;
            var activate = p.Options().OfType<ActivateLocationTask>().SingleOrDefault(t => t.Source == location && t.ActionTarget == target);
            Check(activate != null && copy.Process(activate), "activate Construct Quarter targeting a friendly minion");
            Check(target.Zone == p.GraveyardZone && location.Durability == durability - 1, "Construct Quarter destroys its target and spends a charge");
            var token = p.BoardZone.Single();
            Check(token.Card.Id == "RLK_057t" && token.AttackDamage == 4 && token.Health == 5
                && token.IsRush && token.Card.IsRace(Race.UNDEAD), "Construct Quarter summons a 4/5 Rush Undead");
        });
    }

    private static void DemonHunterCards()
    {
        var game = NewGame(CardClass.DEMONHUNTER);
        var player = game.Player1;
        player.BaseMana = 10;
        Play(game, Core2026Proof.Add(player, "BT_175"));

        Replay(game, "Twin Slice", copy => {
            var p = copy.Player1;
            Check(p.Hero.AttackDamage == 2, "Twin Slice gives the hero +2 Attack");
            Play(copy, Held(p, "BT_175t"));
            Check(p.Hero.AttackDamage == 4, "Second Slice adds another +2 Attack");

            var firstTarget = Core2026Proof.Summon(p.Opponent, "CS2_179");
            var secondTarget = Core2026Proof.Summon(p.Opponent, "CS2_179");
            var interior = Core2026Proof.Add(p, "BT_490");
            var edge = Core2026Proof.Add(p, "BT_490");
            int deck = p.DeckZone.Count;
            Check(firstTarget.HasTaunt && secondTarget.HasTaunt && !OutcastRules.AtEdge(interior) && OutcastRules.AtEdge(edge),
                "Consume Magic fixture puts copies at different hand positions against Taunt minions");
            Play(copy, interior, firstTarget);
            Check(firstTarget.IsSilenced && !firstTarget.HasTaunt && p.DeckZone.Count == deck,
                "Consume Magic silences from the middle of the hand without drawing");
            int hand = p.HandZone.Count;
            Play(copy, edge, secondTarget);
            Check(secondTarget.IsSilenced && !secondTarget.HasTaunt && p.DeckZone.Count == deck - 1 && p.HandZone.Count == hand,
                "Outcast Consume Magic silences and draws one card");

            Play(copy, Core2026Proof.Add(p, "AV_204"));
            Check(p.Hero.Card.Id == "AV_204" && p.BoardZone.Count == 2 && p.BoardZone.All(minion =>
                minion.Card.Id == "AV_204t2" && minion.IsRush && minion.Card.IsRace(Race.DEMON)),
                "Kurtrus summons two Rush Demons");
        });
    }

    private static bool IsBullet(HeroPower power) => power.Card.Id is "WW_0700p1" or "WW_0700p2" or "WW_0700p3"
        or "WW_0700p4" or "WW_0700p5" or "WW_0700p6" or "WW_0700p7";

    private static void CopiedRenoPowers()
    {
        foreach (string hero in new[] { "YOD_009", "WW_0700" })
        {
            var game = NewGame(CardClass.MAGE);
            game.Player1.BaseMana = 10;
            Play(game, Core2026Proof.Add(game.Player1, hero));
            Core2026Proof.End(game);
            var p = game.Player2;
            p.BaseMana = 10;
            Play(game, Core2026Proof.Add(p, "AT_098"));
            var copied = p.Hero.HeroPower;
            Check(copied != p.Opponent.Hero.HeroPower && copied.Card.Id == p.Opponent.Hero.HeroPower.Card.Id
                && copied.ActivatedTrigger != null, "Spelleater installs its own trigger for " + hero);
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            if (hero == "WW_0700")
                Check(IsBullet(p.Hero.HeroPower) && p.Hero.HeroPower.Card.Id != copied.Card.Id
                    && copied.ActivatedTrigger == null, "copied bullet rotates and detaches its old trigger");
            else
                Check(game.HistoryFacts.Query.Casts().Count(f => f.ControllerId == p.Id
                    && f.Outcome == HistoryCastOutcome.Started) == 1, "copied Amazing Reno casts once on its owner's turn");
        }
    }

    private static void HeroCardMechanics()
    {
        // Lightforged Cariel's Immovable Object halves incoming damage BEFORE Armor absorption.
        var paladin = NewGame(CardClass.PALADIN);
        var p = paladin.Player1;
        p.BaseMana = 10;
        Play(paladin, Core2026Proof.Add(p, "AV_206"));
        Check(p.Hero.Armor == 5 && p.Hero.Weapon?.Card.Id == "AV_146", "Cariel gains 5 Armor and equips Immovable Object");
        Core2026Proof.End(paladin);
        var opp = paladin.Player2;
        opp.BaseMana = 10;
        Play(paladin, Core2026Proof.Add(opp, "CS2_029"), p.Hero); // Fireball: 6 -> halved to 3 before Armor
        Check(p.Hero.Armor == 2 && p.Hero.Damage == 0, "Immovable Object halves 6 damage to 3 before Armor");

        var weapon = p.Hero.Weapon;
        int durability = weapon.Durability;
        Play(paladin, Core2026Proof.Add(opp, "NEW1_025"));
        Check(p.Hero.Weapon == weapon && weapon.Durability == durability, "Corsair cannot wear down Immovable Object");
        Play(paladin, Core2026Proof.Add(opp, "EX1_066"));
        Check(p.Hero.Weapon == null, "Ooze can still destroy Immovable Object");

        // Rokara's Grand Slam Honorable Kill triggers on exact lethal (2 dmg -> 2 HP), not overkill (2 dmg -> 1 HP).
        var warrior = NewGame(CardClass.WARRIOR);
        var wp = warrior.Player1;
        wp.BaseMana = 10;
        Play(warrior, Core2026Proof.Add(wp, "AV_202"));
        int armorAfterPlay = wp.Hero.Armor;
        var oneHp = Core2026Proof.Summon(wp.Opponent, "CS2_231"); // 1/1 Wisp
        Check(warrior.Process(HeroPowerTask.Any(wp, oneHp)), "Rokara hero power targets 1-HP minion");
        Check(wp.Hero.Armor == armorAfterPlay, "Overkilling a 1-HP minion does not trigger Honorable Kill");
        Core2026Proof.End(warrior);
        Core2026Proof.End(warrior);
        var twoHp = Core2026Proof.Summon(wp.Opponent, "CS2_172"); // 3/2 Bloodfen Raptor
        Check(warrior.Process(HeroPowerTask.Any(wp, twoHp)), "Rokara hero power targets 2-HP minion");
        Check(wp.Hero.Armor == armorAfterPlay + 4, "Exact lethal on a 2-HP minion triggers Honorable Kill for +4 Armor");

        // Replacing Reno Lone Ranger's Hero Power cancels its start-of-turn rotation trigger.
        var mage = NewGame(CardClass.MAGE);
        var mp = mage.Player1;
        mp.BaseMana = 10;
        Core2026Proof.Summon(mp, "AT_085");
        Play(mage, Core2026Proof.Add(mp, "WW_0700"));
        var first = mp.Hero.HeroPower;
        Check(IsBullet(first) && first.Cost == 1, "Reno equips a real bullet under Maiden of the Lake");
        var shot = mage.CloneExact();
        Check(shot.Process(HeroPowerTask.Any(shot.Player1, shot.Player2.Hero)) && shot.Player2.Hero.Damage == 2,
            "Reno fires the initial bullet on the turn he is played");
        Core2026Proof.End(mage);
        Core2026Proof.End(mage);
        Check(IsBullet(mp.Hero.HeroPower) && mp.Hero.HeroPower.Card.Id != first.Card.Id && mp.Hero.HeroPower.Cost == 1,
            "Maiden of the Lake discounts the rotated bullet");
        mp.UsedMana = 0;
        Play(mage, Core2026Proof.Add(mp, "AV_200"));
        string dawngraspPower = mp.Hero.HeroPower.Card.Id;
        Core2026Proof.End(mage);
        Core2026Proof.End(mage);
        Check(mp.Hero.HeroPower.Card.Id == dawngraspPower, "Replaced Reno Hero Power does not overwrite the new Hero Power");

        // Temporary Hero Power swap (Metamorphosis) pauses Reno's bullet and resumes rotation when restored.
        var dh = NewGame(CardClass.DEMONHUNTER);
        var dp = dh.Player1;
        dp.BaseMana = 10;
        Play(dh, Core2026Proof.Add(dp, "WW_0700"));
        string savedBullet = dp.Hero.HeroPower.Card.Id;
        Check(IsBullet(dp.Hero.HeroPower), "DH Reno equips a rotating bullet");
        dp.UsedMana = 0;
        Play(dh, Core2026Proof.Add(dp, "BT_429"));
        Check(dp.Hero.HeroPower.Card.Id == "BT_429p", "Metamorphosis temporarily replaces Reno's bullet");
        Check(dh.Process(HeroPowerTask.Any(dp, dp.Opponent.Hero)), "First Demonic Blast fires");
        Core2026Proof.End(dh);
        Core2026Proof.End(dh);
        Check(dp.Hero.HeroPower.Card.Id == "BT_429p2", "Paused Reno bullet did not overwrite second Demonic Blast");
        Replay(dh, "Metamorphosis restores Reno bullet", copy => {
            var p = copy.Player1;
            Check(copy.Process(HeroPowerTask.Any(p, p.Opponent.Hero)), "Second Demonic Blast fires");
            Check(p.Hero.HeroPower.Card.Id == savedBullet, "Metamorphosis restores the saved Reno bullet");
            Core2026Proof.End(copy);
            Core2026Proof.End(copy);
            Check(IsBullet(p.Hero.HeroPower) && p.Hero.HeroPower.Card.Id != savedBullet,
                "Restored Reno bullet resumes rotating on the next turn");
        });

        // Nested MultiAura Hero Power cost discounts (e.g. Cult of the Wolf GILA_513e) also apply to replaced powers.
        var wolf = NewGame(CardClass.MAGE);
        var wfp = wolf.Player1;
        wfp.BaseMana = 10;
        Generic.AddEnchantmentBlock(wolf, Cards.FromId("GILA_513e"), wfp.Hero, wfp);
        wolf.AuraUpdate();
        Check(wfp.Hero.HeroPower.Cost == 1, "Cult of the Wolf MultiAura discounts the starting Hero Power");
        Play(wolf, Core2026Proof.Add(wfp, "WW_0700"));
        var wolfFirst = wfp.Hero.HeroPower;
        Check(IsBullet(wolfFirst) && wolfFirst.Cost == 1, "Nested MultiAura discounts Reno's initial bullet");
        Core2026Proof.End(wolf);
        Core2026Proof.End(wolf);
        Check(IsBullet(wfp.Hero.HeroPower) && wfp.Hero.HeroPower.Card.Id != wolfFirst.Card.Id && wfp.Hero.HeroPower.Cost == 1,
            "Nested MultiAura discounts Reno's rotated bullet");
    }
}
