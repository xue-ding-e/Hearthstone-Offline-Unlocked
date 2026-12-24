using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class WildQuickWinsProof
{
    private static readonly string[] Wave10Ids =
    {
        "AT_062", "AT_123", "BOT_256", "CFM_039", "CFM_604", "CFM_670", "CFM_753", "CFM_781",
        "CFM_790", "CFM_815", "FP1_008", "GIL_530", "GIL_681", "GIL_836", "GIL_837", "GIL_838",
        "GVG_059", "GVG_061", "GVG_114", "GVG_123", "ICC_055", "ICC_210", "ICC_214", "ICC_407",
        "ICC_419", "KAR_061", "KAR_069", "LOE_039", "LOOT_013", "LOOT_309", "LOOT_368", "OG_031",
        "OG_044", "OG_340", "TRL_345", "TRL_900", "UNG_019", "UNG_084", "UNG_848", "UNG_852",
        "UNG_912"
    };

    internal static void Run()
    {
        AdmissionAndMetadata();
        CoreReprintOriginals();
        RecruitAuraAndBeastDraws();
        VanillaAndKeywordMinions();
        WitchwoodHofLeftovers();
        Console.WriteLine("PASS Wild Quick Wins (Wave 10, 41 cards)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "WildQuickWins: " + message);

    private static Game NewGame(CardClass heroClass = CardClass.MAGE, CardClass oppClass = CardClass.WARRIOR,
        int seed = 17, List<Card> deck = null, List<Card> oppDeck = null)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Logging = false,
            History = true,
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = heroClass,
            Player2HeroClass = oppClass,
            Player1Deck = deck ?? Deck("CS2_182"),
            Player2Deck = oppDeck ?? Deck("CS2_182")
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            EmptyHand(owner);
            owner.BaseMana = 10;
        }
        return game;
    }

    private static List<Card> Deck(string filler, params string[] topCards) =>
        Enumerable.Repeat(filler, Math.Max(0, 30 - topCards.Length))
            .Concat(topCards)
            .Select(Cards.FromId)
            .ToList();

    private static void EmptyHand(Controller owner)
    {
        foreach (var c in owner.HandZone.ToArray())
        {
            owner.HandZone.Remove(c);
            owner.SetasideZone.Add(c);
        }
    }

    private static IPlayable AddToHand(Controller player, string cardId) =>
        Entity.FromCard(player, Cards.FromId(cardId), zone: player.HandZone);

    private static Minion Summon(Controller player, string cardId) =>
        (Minion)Entity.FromCard(player, Cards.FromId(cardId), zone: player.BoardZone);

    private static void Play(Game game, IPlayable card, ICharacter target = null, int? chooseOneIndex = null)
    {
        var task = card.Controller.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && t.Source?.Id == card.Id
            && (target == null ? t.Target == null : t.Target?.Id == target.Id)
            && (!chooseOneIndex.HasValue || t.ChooseOne == chooseOneIndex.Value));
        Check(task != null && game.Process(task), "legal play of " + card.Card.Id);
    }

    private static void Choose(Game game, Controller player, int index = 0)
    {
        Check(player.Choice != null, "choice prompt exists for " + player.Name);
        int chosenId = player.Choice.Choices[index];
        var pending = game.GetPendingDecisions();
        if (pending.Count > 0)
        {
            var view = pending.Single();
            Check(game.TryAnswer(new DecisionAnswer(view.Id, view.ControllerId, new[] { chosenId }), out var error),
                "answer decision: " + error);
            return;
        }
        Check(game.Process(ChooseTask.Pick(player, chosenId)), "choose option " + index);
    }

    private static void EndTurn(Game game) => Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn");

    private static void AdmissionAndMetadata()
    {
        Check(Wave10Ids.Length == 41 && Wave10Ids.Distinct().Count() == 41, "Wave 10 list has 41 unique IDs");
        foreach (var id in Wave10Ids)
        {
            var card = Cards.FromId(id);
            Check(card != null, id + " exists");
            Check(card.Collectible, id + " must be collectible");
            Check(card.Implemented, id + " must be implemented");
            Check(WildCatalog.IsAdmitted(id), id + " must be admitted in WildCatalog");
        }
        Check(WildCatalog.CurrentPoolVersion >= 10, "WildCatalog currentPoolVersion bumped to at least 10");

        // Token check for Ball of Spiders (AT_062).
        var webspinner = Cards.FromId("FP1_011");
        Check(webspinner != null && webspinner.Implemented, "FP1_011 Webspinner must be implemented");

        // Verify key Wild-vs-Core stats and tags against facts/violet-hold-2026-09.json.
        var halazzi = Cards.FromId("TRL_900");
        Check(halazzi.Cost == 5 && halazzi.ATK == 3 && halazzi.Health == 2 && !halazzi.Rush && halazzi[GameTag.RUSH] == 0,
            "TRL_900 is 5m 3/2 without Rush on itself");
        var lynx = Cards.FromId("TRL_348t");
        Check(lynx.Cost == 1 && lynx.ATK == 1 && lynx.Health == 1 && lynx.Rush && lynx.IsRace(Race.BEAST),
            "TRL_348t Lynx is 1m 1/1 Beast with Rush");

        var kragwa = Cards.FromId("TRL_345");
        Check(kragwa.Cost == 6 && kragwa.ATK == 4 && kragwa.Health == 6 && kragwa.IsRace(Race.BEAST),
            "TRL_345 Krag'wa is 6m 4/6 Beast");

        var wickerflame = Cards.FromId("CFM_815");
        Check(wickerflame.Cost == 3 && wickerflame.ATK == 3 && wickerflame.Health == 3
            && wickerflame.DivineShield && wickerflame.Taunt && wickerflame.LifeSteal,
            "CFM_815 Wickerflame Burnbristle is 3m 3/3 Divine Shield Taunt Lifesteal");

        var amalgam = Cards.FromId("GIL_681");
        Check(amalgam.Cost == 3 && amalgam.ATK == 3 && amalgam.Health == 4 && amalgam.IsRace(Race.ALL),
            "GIL_681 Nightmare Amalgam is 3m 3/4 Race.ALL");

        var eel = Cards.FromId("GIL_530");
        Check(eel.Cost == 2 && eel.ATK == 2 && eel.Health == 3 && eel.IsRace(Race.BEAST),
            "GIL_530 Murkspark Eel is 2m 2/3 Beast");
        var moth = Cards.FromId("GIL_837");
        Check(moth.Cost == 5 && moth.ATK == 4 && moth.Health == 4 && moth.IsRace(Race.BEAST),
            "GIL_837 Glitter Moth is 5m 4/4 Beast");
        var cat = Cards.FromId("GIL_838");
        Check(cat.Cost == 3 && cat.ATK == 3 && cat.Health == 3 && cat.SpellPower == 1 && cat.IsRace(Race.BEAST),
            "GIL_838 Black Cat is 3m 3/3 Spell Damage +1 Beast");
    }

    private static void CoreReprintOriginals()
    {
        // GVG_059 Coghammer: 3m 2/3 weapon; gives a random friendly minion Divine Shield and Taunt.
        {
            var g = NewGame(CardClass.PALADIN);
            var wisp = Summon(g.Player1, "CS2_231");
            Play(g, AddToHand(g.Player1, "GVG_059"));
            Check(g.Player1.Hero.Weapon?.Card.Id == "GVG_059" && g.Player1.Hero.Weapon.AttackDamage == 2
                && g.Player1.Hero.Weapon.Durability == 3, "GVG_059 equips 2/3 weapon");
            Check(wisp.HasDivineShield && wisp.HasTaunt, "GVG_059 grants Divine Shield and Taunt");
        }

        // Sword of Justice buffs each Recruit before Muster for Battle replaces it.
        foreach (int freeSlots in new[] { 7, 1, 0 })
        {
            var g = NewGame(CardClass.PALADIN);
            for (int i = freeSlots; i < 7; i++)
                Summon(g.Player1, "CS2_182");
            Play(g, AddToHand(g.Player1, "EX1_366"));
            Play(g, AddToHand(g.Player1, "GVG_061"));
            var recruits = g.Player1.BoardZone.Where(m => m.Card.Id == "CS2_101t").ToArray();
            Check(recruits.Length == Math.Min(3, freeSlots) && recruits.All(m => m.AttackDamage == 2 && m.Health == 2),
                $"GVG_061 with {freeSlots} free slots summons and buffs Recruits: "
                + string.Join(", ", recruits.Select(m => $"{m.AttackDamage}/{m.Health}")));
            Check(g.Player1.Hero.Weapon?.Card.Id == "CS2_091" && g.Player1.Hero.Weapon.AttackDamage == 1
                && g.Player1.Hero.Weapon.Durability == 4, "GVG_061 equips 1/4 Light's Justice");
        }

        // GVG_114 Sneed's Old Shredder: Deathrattle summons a random Legendary minion.
        {
            var g = NewGame();
            var target = Summon(g.Player1, "GVG_114");
            Play(g, AddToHand(g.Player1, "EX1_279"), target); // Pyroblast kills 5/7
            Check(g.Player1.BoardZone.Count == 1 && g.Player1.BoardZone[0].Card.Rarity == Rarity.LEGENDARY,
                "GVG_114 Deathrattle summons a Legendary minion");
        }

        // AT_062 Ball of Spiders: summon three 1/1 Webspinners (FP1_011); Webspinner Deathrattle adds a Beast.
        {
            var g = NewGame(CardClass.HUNTER);
            Play(g, AddToHand(g.Player1, "AT_062"));
            Check(g.Player1.BoardZone.Count == 3 && g.Player1.BoardZone.All(m => m.Card.Id == "FP1_011"),
                "AT_062 summons three FP1_011 Webspinners");
            var spider = g.Player1.BoardZone[0];
            Play(g, AddToHand(g.Player1, "CS2_029"), spider);
            Check(g.Player1.HandZone.Count == 1 && g.Player1.HandZone[0].Card.Type == CardType.MINION
                && g.Player1.HandZone[0].Card.IsRace(Race.BEAST), "FP1_011 Deathrattle adds a random Beast to hand");
        }

        // AT_123 Chillmaw: Taunt; Deathrattle deals 3 to all minions only if holding a Dragon.
        {
            var withDragon = NewGame();
            AddToHand(withDragon.Player1, "CS2_189");
            AddToHand(withDragon.Player1, "EX1_561"); // Alexstrasza (Dragon)
            var chill1 = Summon(withDragon.Player1, "AT_123");
            var yeti1 = Summon(withDragon.Player2, "CS2_182");
            Check(chill1.HasTaunt, "AT_123 has Taunt");
            Play(withDragon, AddToHand(withDragon.Player1, "CS2_029"), chill1);
            Check(yeti1.Health == 2, "AT_123 deals 3 to all minions when holding a Dragon");

            var noDragon = NewGame();
            var chill2 = Summon(noDragon.Player1, "AT_123");
            var yeti2 = Summon(noDragon.Player2, "CS2_182");
            Play(noDragon, AddToHand(noDragon.Player1, "CS2_029"), chill2);
            Check(yeti2.Health == 5, "AT_123 does not trigger Deathrattle without Dragon in hand");
        }

        // LOE_039 Gorillabot A-3: Battlecry Discovers a Mech only if controlling another Mech.
        {
            var noMech = NewGame();
            Play(noMech, AddToHand(noMech.Player1, "LOE_039"));
            Check(noMech.Player1.Choice == null && noMech.Player1.HandZone.Count == 0,
                "LOE_039 does not Discover without another Mech");

            var withMech = NewGame();
            Summon(withMech.Player1, "GVG_123"); // Mech
            Play(withMech, AddToHand(withMech.Player1, "LOE_039"));
            Check(withMech.Player1.Choice != null, "LOE_039 offers Discover choice with another Mech");
            Choose(withMech, withMech.Player1, 0);
            Check(withMech.Player1.HandZone.Count == 1 && withMech.Player1.HandZone[0].Card.IsRace(Race.MECHANICAL),
                "LOE_039 adds chosen Mech to hand");

            foreach (bool awake in new[] { false, true })
            {
                var g = NewGame();
                var mech = Summon(g.Player1, "GVG_123");
                Play(g, AddToHand(g.Player1, "BT_737"), mech);
                Check(mech.IsDormant, "Maiev makes the only other Mech Dormant");
                if (awake)
                    Check(DormantRules.Awaken(mech), "Mech awakens");
                var gorillabot = AddToHand(g.Player1, "LOE_039");
                Check(PoweredUp.IsMet(gorillabot) == awake, "LOE_039 glows only for the awakened Mech");
                Play(g, gorillabot);
                Check((g.Player1.Choice != null) == awake, "LOE_039 Discovers only for the awakened Mech");
            }
        }

        // OG_031 Hammer of Twilight: 5m 4/2 weapon; Deathrattle summons 4/2 Elemental (OG_031a).
        {
            var g = NewGame(CardClass.SHAMAN);
            Play(g, AddToHand(g.Player1, "OG_031"));
            Check(g.Player1.Hero.Weapon?.Card.Id == "OG_031" && g.Player1.Hero.Weapon.AttackDamage == 4
                && g.Player1.Hero.Weapon.Durability == 2, "OG_031 equips 4/2 weapon");
            EndTurn(g);
            Play(g, AddToHand(g.Player2, "EX1_066")); // Acidic Swamp Ooze destroys opponent's weapon
            Check(g.Player1.BoardZone.Count == 1 && g.Player1.BoardZone[0].Card.Id == "OG_031a"
                && g.Player1.BoardZone[0].AttackDamage == 4 && g.Player1.BoardZone[0].Health == 2
                && g.Player1.BoardZone[0].Card.IsRace(Race.ELEMENTAL), "OG_031 Deathrattle summons 4/2 Elemental");
        }

        // OG_044 Fandral Staghelm: Choose One cards trigger both effects combined.
        {
            var g = NewGame(CardClass.DRUID);
            var fandral = Summon(g.Player1, "OG_044");
            Play(g, AddToHand(g.Player1, "EX1_160")); // Power of the Wild: +1/+1 OR summon 3/2 Panther
            var panther = g.Player1.BoardZone.FirstOrDefault(m => m.Card.Id == "EX1_160t");
            Check(panther != null, "OG_044 summons 3/2 Panther from Choose One");
            Check(fandral.AttackDamage == 4 && fandral.Health == 7 && panther.AttackDamage == 4 && panther.Health == 3,
                "OG_044 also grants +1/+1 from Choose One");
        }

        // KAR_061 The Curator: Taunt; Battlecry draws a Beast, Dragon, and Murloc.
        {
            var g = NewGame(deck: Deck("CS2_182", "CS2_173", "CS2_120", "EX1_561"));
            Play(g, AddToHand(g.Player1, "KAR_061"));
            Check(g.Player1.BoardZone[0].HasTaunt, "KAR_061 has Taunt");
            Check(g.Player1.HandZone.Count == 3
                && g.Player1.HandZone.Any(c => c.Card.Id == "CS2_120")
                && g.Player1.HandZone.Any(c => c.Card.Id == "EX1_561")
                && g.Player1.HandZone.Any(c => c.Card.Id == "CS2_173"),
                "KAR_061 draws a Beast, Dragon, and Murloc");
        }

        // KAR_069 Swashburglar: adds a random card from opponent's class.
        {
            var g = NewGame(CardClass.ROGUE, CardClass.MAGE);
            Play(g, AddToHand(g.Player1, "KAR_069"));
            Check(g.Player1.HandZone.Count == 1 && g.Player1.HandZone[0].Card.Class == CardClass.MAGE,
                "KAR_069 adds a card from opponent's class");
        }

        // CFM_604 Greater Healing Potion: Wild restores 12 Health and does NOT draw a card.
        {
            var g = NewGame(CardClass.PRIEST);
            g.Player1.Hero.TakeDamage(g.Player2.Hero, 15, combat: false);
            int beforeHealth = g.Player1.Hero.Health;
            Play(g, AddToHand(g.Player1, "CFM_604"), g.Player1.Hero);
            Check(g.Player1.Hero.Health == beforeHealth + 12, "CFM_604 restores 12 Health");
            Check(g.Player1.HandZone.Count == 0, "CFM_604 Wild does NOT draw a card");
        }

        // CFM_670 Mayor Noggenfogger: targets are chosen randomly across legal targets.
        {
            bool hitHero = false;
            bool hitOtherMinion = false;
            for (int seed = 1; seed <= 25; seed++)
            {
                var g = NewGame(seed: seed);
                var mayor = Summon(g.Player2, "CFM_670");
                var yeti = Summon(g.Player2, "CS2_182");
                Play(g, AddToHand(g.Player1, "CS2_024"), yeti);
                hitHero |= g.Player1.Hero.Damage == 3 || g.Player2.Hero.Damage == 3;
                hitOtherMinion |= mayor.Damage == 3;
            }
            Check(hitHero && hitOtherMinion, "CFM_670 redirects Frostbolt to both a hero and a different minion across seeds");
        }

        // CFM_753 Grimestreet Outfitter: Battlecry gives all minions in hand +1/+1 (not spells).
        {
            var g = NewGame(CardClass.PALADIN);
            var minionInHand = (Minion)AddToHand(g.Player1, "CS2_182");
            var spellInHand = AddToHand(g.Player1, "CS2_029");
            Play(g, AddToHand(g.Player1, "CFM_753"));
            Check(minionInHand.AttackDamage == 5 && minionInHand.Health == 6 && spellInHand.Card.Type == CardType.SPELL,
                "CFM_753 gives minions in hand +1/+1");
        }

        // CFM_781 Shaku, the Collector: Stealth; whenever it attacks, add random card from opponent's class.
        {
            var g = NewGame(CardClass.ROGUE, CardClass.MAGE);
            var shaku = Summon(g.Player1, "CFM_781");
            shaku.IsExhausted = false;
            Check(shaku.HasStealth, "CFM_781 has Stealth");
            var atk = MinionAttackTask.Any(g.Player1, shaku, g.Player2.Hero);
            Check(atk != null && g.Process(atk), "CFM_781 attacks enemy hero");
            Check(g.Player1.HandZone.Count == 1 && g.Player1.HandZone[0].Card.Class == CardClass.MAGE,
                "CFM_781 adds a card from opponent's class when attacking");
        }

        // CFM_790 Dirty Rat: Taunt; opponent summons a random minion from their hand (ignores spells).
        {
            var g = NewGame();
            var spell = AddToHand(g.Player2, "CS2_029");
            var minion = AddToHand(g.Player2, "CS2_182");
            Play(g, AddToHand(g.Player1, "CFM_790"));
            Check(g.Player1.BoardZone[0].HasTaunt, "CFM_790 has Taunt");
            Check(g.Player2.BoardZone.Count == 1 && g.Player2.BoardZone[0].Id == minion.Id
                && g.Player2.HandZone.Contains(spell), "CFM_790 pulls a minion from opponent's hand and leaves spells");
        }

        // UNG_084 Fire Plume Phoenix: Wild Battlecry deals 2 damage (NOT 3).
        {
            var g = NewGame();
            Play(g, AddToHand(g.Player1, "UNG_084"), g.Player2.Hero);
            Check(g.Player2.Hero.Health == 28, "UNG_084 Wild deals 2 damage, not 3");
        }

        // UNG_848 Primordial Drake: Taunt; Battlecry deals 2 damage to all other minions.
        {
            var g = NewGame();
            var ally = Summon(g.Player1, "CS2_182");
            var enemy = Summon(g.Player2, "CS2_182");
            Play(g, AddToHand(g.Player1, "UNG_848"));
            var drake = g.Player1.BoardZone.Single(m => m.Card.Id == "UNG_848");
            Check(drake.HasTaunt && drake.Health == 8 && ally.Health == 3 && enemy.Health == 3,
                "UNG_848 has Taunt and deals 2 damage to all other minions");
        }

        // UNG_912 Jeweled Macaw: Battlecry adds a random Beast to hand.
        {
            var g = NewGame(CardClass.HUNTER);
            Play(g, AddToHand(g.Player1, "UNG_912"));
            Check(g.Player1.HandZone.Count == 1 && g.Player1.HandZone[0].Card.Type == CardType.MINION
                && g.Player1.HandZone[0].Card.IsRace(Race.BEAST), "UNG_912 adds a random Beast to hand");
        }

        // ICC_055 Drain Soul: Lifesteal; Wild deals 2 damage to a minion (NOT 3).
        {
            var g = NewGame(CardClass.WARLOCK);
            g.Player1.Hero.TakeDamage(g.Player2.Hero, 10, combat: false);
            var yeti = Summon(g.Player2, "CS2_182");
            Play(g, AddToHand(g.Player1, "ICC_055"), yeti);
            Check(yeti.Health == 3 && g.Player1.Hero.Health == 22, "ICC_055 Wild deals 2 damage (not 3) with Lifesteal");
        }

        // ICC_210 Shadow Ascendant: end of turn gives another random friendly minion +1/+1.
        {
            var g = NewGame(CardClass.PRIEST);
            var asc = Summon(g.Player1, "ICC_210");
            var ally = Summon(g.Player1, "CS2_182");
            EndTurn(g);
            Check(asc.AttackDamage == 2 && asc.Health == 2 && ally.AttackDamage == 5 && ally.Health == 6,
                "ICC_210 buffs another friendly minion +1/+1 at end of turn");
        }

        // ICC_214 Obsidian Statue: Taunt, Lifesteal; Deathrattle destroys a random enemy minion.
        {
            var g = NewGame(CardClass.PRIEST);
            g.Player1.Hero.TakeDamage(g.Player2.Hero, 10, combat: false);
            var statue = Summon(g.Player1, "ICC_214");
            var enemy = Summon(g.Player2, "CS2_182");
            Check(statue.HasTaunt && statue.HasLifeSteal, "ICC_214 has Taunt and Lifesteal");
            statue.IsExhausted = false;
            Check(g.Process(MinionAttackTask.Any(g.Player1, statue, g.Player2.Hero)), "ICC_214 attacks");
            Check(g.Player1.Hero.Health == 24, "ICC_214 Lifesteal heals hero for 4");
            Play(g, AddToHand(g.Player1, "EX1_279"), statue);
            Check(g.Player2.BoardZone.Count == 0 && enemy.IsDead, "ICC_214 Deathrattle destroys random enemy minion");
        }

        // ICC_407 Gnomeferatu: removes top card of opponent's deck.
        {
            var g = NewGame(CardClass.WARLOCK);
            var top = Entity.FromCard(g.Player2, Cards.FromId("CS2_029"));
            g.Player2.DeckZone.PutOnTop(top);
            int before = g.Player2.DeckZone.Count;
            Play(g, AddToHand(g.Player1, "ICC_407"));
            Check(g.Player2.DeckZone.Count == before - 1
                && g.Player2.GraveyardZone.Any(c => c.Card.Id == "CS2_029"),
                "ICC_407 removes opponent's top deck card");
        }

        // LOOT_013 Vulgar Homunculus: Taunt; Battlecry deals 2 damage to your hero.
        {
            var g = NewGame(CardClass.WARLOCK);
            Play(g, AddToHand(g.Player1, "LOOT_013"));
            Check(g.Player1.BoardZone[0].HasTaunt && g.Player1.Hero.Health == 28,
                "LOOT_013 has Taunt and deals 2 damage to own hero");
        }

        // LOOT_309 Oaken Summons: Gain 6 Armor. Recruit a minion that costs (4) or less.
        {
            var g = NewGame(CardClass.DRUID, deck: Deck("CS2_222", "CS2_182")); // Stormwind Champion (7), Yeti (4)
            Play(g, AddToHand(g.Player1, "LOOT_309"));
            Check(g.Player1.Hero.Armor == 6 && g.Player1.BoardZone.Count == 1
                && g.Player1.BoardZone[0].Card.Id == "CS2_182",
                "LOOT_309 gains 6 Armor and Recruits a minion costing 4 or less");
        }

        // LOOT_368 Voidlord: Taunt; Deathrattle summons three 1/3 Voidwalkers with Taunt.
        {
            var g = NewGame(CardClass.WARLOCK);
            var vl = Summon(g.Player1, "LOOT_368");
            Check(vl.HasTaunt, "LOOT_368 has Taunt");
            Play(g, AddToHand(g.Player1, "EX1_279"), vl);
            Check(g.Player1.BoardZone.Count == 3 && g.Player1.BoardZone.All(m => m.Card.Id == "CS2_065"
                && m.AttackDamage == 1 && m.Health == 3 && m.HasTaunt),
                "LOOT_368 Deathrattle summons three 1/3 Voidwalkers with Taunt");
        }

        // GIL_836 Blazing Invocation: Wild Discovers a Battlecry minion with NO cost discount.
        {
            var g = NewGame(CardClass.SHAMAN);
            Play(g, AddToHand(g.Player1, "GIL_836"));
            Check(g.Player1.Choice != null, "GIL_836 prompts Discover");
            Choose(g, g.Player1, 0);
            Check(g.Player1.HandZone.Count == 1, "GIL_836 adds 1 minion to hand");
            var picked = g.Player1.HandZone[0];
            Check(picked.Card.Type == CardType.MINION && picked.Card[GameTag.BATTLECRY] != 0, "GIL_836 discovers a Battlecry minion");
            Check(picked.Cost == picked.Card.Cost, "GIL_836 Wild applies NO cost discount");
        }

        // BOT_256 Astromancer: Battlecry summons a random minion with Cost equal to hand size.
        {
            var g = NewGame(CardClass.MAGE);
            AddToHand(g.Player1, "CS2_182");
            AddToHand(g.Player1, "CS2_182");
            AddToHand(g.Player1, "CS2_182");
            Play(g, AddToHand(g.Player1, "BOT_256")); // hand size after playing = 3
            var summoned = g.Player1.BoardZone.Single(m => m.Card.Id != "BOT_256");
            Check(summoned.Card.Cost == 3, "BOT_256 summons a minion with Cost equal to hand size (3)");
        }

        // TRL_345 Krag'wa, the Frog: returns previous turn's spells in shuffled order keeping duplicates.
        {
            var g = NewGame(CardClass.SHAMAN, seed: 2);
            var kragwaEmpty = AddToHand(g.Player1, "TRL_345");
            Play(g, kragwaEmpty);
            Check(g.Player1.HandZone.IsEmpty, "TRL_345 with no previous own turn returns nothing");
            // Older own turn spell must be excluded.
            Play(g, AddToHand(g.Player1, "GAME_005"));
            EndTurn(g); Play(g, AddToHand(g.Player2, "GAME_005")); EndTurn(g);
            // Previous own turn: two Coins + one Fireball.
            string[] history = { "CS2_029", "GAME_005", "GAME_005" };
            Play(g, AddToHand(g.Player1, "CS2_029"), g.Player2.Hero);
            Play(g, AddToHand(g.Player1, "GAME_005"));
            Play(g, AddToHand(g.Player1, "GAME_005"));
            EndTurn(g); Play(g, AddToHand(g.Player2, "GAME_005")); EndTurn(g);
            EmptyHand(g.Player1);
            var before = g.CloneExact(history: true);
            var rng = g.Random.Clone();
            var expected = history.ToList();
            expected.Shuffle(rng);
            var body = AddToHand(g.Player1, "TRL_345");
            Play(g, body);
            Check(g.Player1.HandZone.Select(c => c.Card.Id).SequenceEqual(expected)
                && g.Player1.HandZone.Count(c => c.Card.Id == "GAME_005") == 2
                && g.Player1.HandZone.All(c => c[GameTag.DISPLAYED_CREATOR] == body.Id),
                "TRL_345 returns previous own turn spells in shuffled order preserving duplicates");
            var snapshot = before.SaveSnapshot();
            var restored = Game.LoadSnapshotWithPools(snapshot, before.OfflinePools);
            Play(restored, AddToHand(restored.Player1, "TRL_345"));
            Check(Canonical.State(g) == Canonical.State(restored), "TRL_345 survives snapshot/restore deterministically");
        }

        // TRL_900 Halazzi, the Lynx: 5m 3/2 without Rush; fills hand with 1/1 Rush Lynxes.
        {
            var g = NewGame(CardClass.HUNTER);
            AddToHand(g.Player1, "CS2_182");
            AddToHand(g.Player1, "CS2_182");
            Play(g, AddToHand(g.Player1, "TRL_900")); // leaves 2 cards, fills 8 slots
            var halazzi = g.Player1.BoardZone.Single();
            Check(halazzi.AttackDamage == 3 && halazzi.Health == 2 && halazzi[GameTag.RUSH] == 0,
                "TRL_900 Wild enters as 3/2 without Rush");
            Check(g.Player1.HandZone.Count == 10
                && g.Player1.HandZone.Count(c => c.Card.Id == "TRL_348t") == 8,
                "TRL_900 fills hand to 10 with 1/1 Rush Lynxes");
        }
    }

    private static void RecruitAuraAndBeastDraws()
    {
        var paladinGame = NewGame(CardClass.PALADIN);
        var paladin = paladinGame.Player1;
        var recruit = Summon(paladin, "CS2_101t");
        var alternate = Summon(paladin, "CS2_101t2");
        var wisp = Summon(paladin, "CS2_231");
        Check(alternate.Card[(GameTag)3444] == 1, "alternate Recruit fixture has the Recruit tag");
        Play(paladinGame, AddToHand(paladin, "AT_075"));
        Check(recruit.AttackDamage == 2 && alternate.AttackDamage == 2 && wisp.AttackDamage == 1,
            "AT_075 gives both Recruit variants +1 Attack and leaves other minions alone");

        var game = NewGame();
        var owner = game.Player1;
        var opponent = game.Player2;
        Play(game, AddToHand(owner, "TRL_405"));
        var friendlyBeast = (Minion)Entity.FromCard(owner, Cards.FromId("CS2_120"));
        var opposingBeast = (Minion)Entity.FromCard(opponent, Cards.FromId("CS2_120"));
        owner.DeckZone.PutOnTop(friendlyBeast);
        opponent.DeckZone.PutOnTop(opposingBeast);

        EndTurn(game);
        Check(opposingBeast.Zone == opponent.HandZone && opposingBeast.AttackDamage == 2 && opposingBeast.Health == 3,
            "TRL_405 leaves an opposing Beast draw at 2/3");
        EndTurn(game);
        Check(friendlyBeast.Zone == owner.HandZone && friendlyBeast.AttackDamage == 4 && friendlyBeast.Health == 5,
            "TRL_405 gives the owner's Beast draw +2/+2");
    }

    private static void VanillaAndKeywordMinions()
    {
        // Elusive minions: FP1_008, OG_340, UNG_019, UNG_852, ICC_419
        foreach (var (id, atk, hp, taunt) in new[]
        {
            ("FP1_008", 4, 6, false),
            ("OG_340", 5, 9, true),
            ("UNG_019", 2, 1, false),
            ("UNG_852", 12, 12, false),
            ("ICC_419", 4, 3, false),
        })
        {
            var g = NewGame();
            var m = Summon(g.Player2, id);
            Check(m.AttackDamage == atk && m.Health == hp && m.HasTaunt == taunt,
                $"{id} stats ({atk}/{hp}) and Taunt={taunt}");
            Check(m.CantBeTargetedBySpells && m.CantBeTargetedByHeroPowers, $"{id} has Elusive tags");
            var fireball = AddToHand(g.Player1, "CS2_029");
            Check(!fireball.IsValidPlayTarget(m), $"{id} cannot be targeted by spells");
            Check(!g.Player1.Hero.HeroPower.IsValidPlayTarget(m), $"{id} cannot be targeted by Hero Power");
            Check(!g.Player1.Options().Any(t => t.Target?.Id == m.Id && t.PlayerTaskType == PlayerTaskType.PLAY_CARD),
                $"{id} not offered in legal PLAY_CARD options");
        }

        // Spell Damage +1 minions: GVG_123 (3/3 Mech), CFM_039 (0/7 Demon)
        foreach (var (id, atk, hp, race) in new[]
        {
            ("GVG_123", 3, 3, Race.MECHANICAL),
            ("CFM_039", 0, 7, Race.DEMON),
        })
        {
            var g = NewGame();
            var m = Summon(g.Player1, id);
            Check(m.AttackDamage == atk && m.Health == hp && m.Card.IsRace(race) && m.SpellPower == 1,
                $"{id} stats ({atk}/{hp}), race {race}, Spell Damage +1");
            Play(g, AddToHand(g.Player1, "CS2_029"), g.Player2.Hero);
            Check(g.Player2.Hero.Health == 23, $"{id} boosts Fireball from 6 to 7");
        }

        // CFM_815 Wickerflame Burnbristle: 3/3 Divine Shield, Taunt, Lifesteal.
        {
            var g = NewGame(CardClass.PALADIN);
            g.Player1.Hero.TakeDamage(g.Player2.Hero, 10, combat: false);
            var wf = Summon(g.Player1, "CFM_815");
            Check(wf.HasDivineShield && wf.HasTaunt && wf.HasLifeSteal, "CFM_815 has DS/Taunt/Lifesteal");
            wf.IsExhausted = false;
            Check(g.Process(MinionAttackTask.Any(g.Player1, wf, g.Player2.Hero)), "CFM_815 attacks enemy hero");
            Check(g.Player1.Hero.Health == 23, "CFM_815 Lifesteal heals hero for 3");
        }

        // GIL_681 Nightmare Amalgam: 3/4 Race.ALL (drawn by Curator for any of Beast/Dragon/Murloc).
        {
            var g = NewGame(deck: Deck("CS2_182", "GIL_681"));
            Play(g, AddToHand(g.Player1, "KAR_061"));
            Check(g.Player1.HandZone.Count == 1 && g.Player1.HandZone[0].Card.Id == "GIL_681",
                "GIL_681 matches tribe searches via Race.ALL");
        }
    }

    private static void WitchwoodHofLeftovers()
    {
        // GIL_530 Murkspark Eel: even-only current deck deals 2 damage; odd card disables targeting & damage.
        {
            var even = NewGame(CardClass.SHAMAN, deck: Deck("CS2_182"));
            var eel = AddToHand(even.Player1, "GIL_530");
            Check(eel.ValidPlayTargets.Contains(even.Player2.Hero), "GIL_530 can target with even-only deck");
            Play(even, eel, even.Player2.Hero);
            Check(even.Player2.Hero.Health == 28, "GIL_530 deals 2 damage with even-only deck");

            // Started with 1 odd card on top -> disabled until drawn, then ENABLED live!
            var drawToEven = NewGame(CardClass.SHAMAN, deck: Deck("CS2_182"));
            drawToEven.Player1.DeckZone.PutOnTop(Entity.FromCard(drawToEven.Player1, Cards.FromId("CS2_189")));
            var eel2 = AddToHand(drawToEven.Player1, "GIL_530");
            Check(!eel2.ValidPlayTargets.Contains(drawToEven.Player2.Hero), "GIL_530 not targetable while odd card is in deck");
            Generic.Draw(drawToEven.Player1); // removes CS2_189 (cost 1)
            Check(eel2.ValidPlayTargets.Contains(drawToEven.Player2.Hero), "GIL_530 activates after drawing last odd card");
            Play(drawToEven, eel2, drawToEven.Player2.Hero);
            Check(drawToEven.Player2.Hero.Health == 28, "GIL_530 deals 2 damage after drawing last odd card");

            // Odd card stays in deck -> plays untargeted, deals no damage.
            var hasOdd = NewGame(CardClass.SHAMAN, deck: Deck("CS2_182"));
            hasOdd.Player1.DeckZone.PutOnTop(Entity.FromCard(hasOdd.Player1, Cards.FromId("CS2_189")));
            var eel3 = AddToHand(hasOdd.Player1, "GIL_530");
            Play(hasOdd, eel3);
            Check(hasOdd.Player2.Hero.Health == 30, "GIL_530 deals no damage with odd card in deck");

            // Shuffling an odd card into an even-only deck turns GIL_530 off.
            var shuffledOdd = NewGame(CardClass.SHAMAN, deck: Deck("CS2_182"));
            var eel4 = AddToHand(shuffledOdd.Player1, "GIL_530");
            Generic.ShuffleIntoDeck(shuffledOdd.Player1, shuffledOdd.Player1.Hero,
                Entity.FromCard(shuffledOdd.Player1, Cards.FromId("CS2_189")));
            Check(!eel4.ValidPlayTargets.Contains(shuffledOdd.Player2.Hero), "GIL_530 disables when odd card is shuffled in");
            Play(shuffledOdd, eel4);
            Check(shuffledOdd.Player2.Hero.Health == 30, "GIL_530 deals no damage after odd card is shuffled in");
        }

        // GIL_837 Glitter Moth: odd-only current deck doubles Health of other friendly minions.
        {
            var odd = NewGame(CardClass.PRIEST, deck: Deck("CS2_189"));
            var ally = Summon(odd.Player1, "CS2_182"); // 4/5
            var damaged = Summon(odd.Player1, "CS2_182");
            damaged.Damage = 2;
            Play(odd, AddToHand(odd.Player1, "GIL_837"));
            Check(damaged.Health == 6 && damaged.Damage == 2, "GIL_837 adds current Health to a damaged 3/5 minion");
            var moth = odd.Player1.BoardZone.Single(m => m.Card.Id == "GIL_837");
            Check(ally.Health == 10 && moth.Health == 4, "GIL_837 doubles other friendly minions' Health (not itself)");

            // Started with 1 even card on top -> drawing it activates Glitter Moth live!
            var drawToOdd = NewGame(CardClass.PRIEST, deck: Deck("CS2_189"));
            drawToOdd.Player1.DeckZone.PutOnTop(Entity.FromCard(drawToOdd.Player1, Cards.FromId("CS2_182")));
            var ally2 = Summon(drawToOdd.Player1, "CS2_182");
            Generic.Draw(drawToOdd.Player1);
            Play(drawToOdd, AddToHand(drawToOdd.Player1, "GIL_837"));
            Check(ally2.Health == 10, "GIL_837 activates after drawing last even card");

            // Even card stays in deck -> no buff.
            var hasEven = NewGame(CardClass.PRIEST, deck: Deck("CS2_189"));
            hasEven.Player1.DeckZone.PutOnTop(Entity.FromCard(hasEven.Player1, Cards.FromId("CS2_182")));
            var ally3 = Summon(hasEven.Player1, "CS2_182");
            Play(hasEven, AddToHand(hasEven.Player1, "GIL_837"));
            Check(ally3.Health == 5, "GIL_837 does not buff with even card in deck");
        }

        // GIL_838 Black Cat: Spell Damage +1; odd-only current deck draws a card.
        {
            var odd = NewGame(CardClass.MAGE, deck: Deck("CS2_189"));
            Play(odd, AddToHand(odd.Player1, "GIL_838"));
            Check(odd.Player1.HandZone.Count == 1, "GIL_838 draws a card with odd-only deck");
            Play(odd, AddToHand(odd.Player1, "CS2_029"), odd.Player2.Hero);
            Check(odd.Player2.Hero.Health == 23, "GIL_838 Spell Damage +1 boosts Fireball to 7");

            // Drawing the last even card activates Black Cat live!
            var drawToOdd = NewGame(CardClass.MAGE, deck: Deck("CS2_189"));
            drawToOdd.Player1.DeckZone.PutOnTop(Entity.FromCard(drawToOdd.Player1, Cards.FromId("CS2_182")));
            Generic.Draw(drawToOdd.Player1);
            EmptyHand(drawToOdd.Player1);
            Play(drawToOdd, AddToHand(drawToOdd.Player1, "GIL_838"));
            Check(drawToOdd.Player1.HandZone.Count == 1, "GIL_838 activates after drawing last even card");

            // Even card stays in deck -> does not draw.
            var hasEven = NewGame(CardClass.MAGE, deck: Deck("CS2_189"));
            hasEven.Player1.DeckZone.PutOnTop(Entity.FromCard(hasEven.Player1, Cards.FromId("CS2_182")));
            Play(hasEven, AddToHand(hasEven.Player1, "GIL_838"));
            Check(hasEven.Player1.HandZone.Count == 0, "GIL_838 does not draw with even card in deck");
        }
    }
}
