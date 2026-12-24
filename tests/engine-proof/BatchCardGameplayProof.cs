using System.IO;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Snapshots;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class BatchCardGameplayProof
{
    [GroupProof("batch-card-gameplay")]
    internal static void Run()
    {
        PoisonSeeds();
        TwistingNetherDeathrattleOrder();
        DragonSoul();
        Amirdrassil();
        LocationDefinitionCompatibility();
        PreV8LocationArchiveDecode();
        ArchivedDeathSelectionDefinitions();
        Soletos();
        DeckPatchesTransformTrigger();
        MalorneDeathSelection();
        FullBoardDiamondSpellstone();
        ReplayedMalorneDeathrattle();
        RemainingDeathrattleConsumers();
        UndatakahSkipsGrantedDeathrattle();
        ComposedHistoryEnrollment();
        CopiedCostTransform();
        HeldCostAuraOrdering();
        HeldCostAuraSupersededTransform();
        TogwaggleDeckSwap();
        KeymasterAlabasterExplicitCost();
        Console.WriteLine("PASS Poison Seeds (3 board shapes and 2 Deathrattle orders), Twisting Nether shares the serialized Deathrattle order, Dragon Soul (including full board), Amirdrassil (3 charges and definition compatibility), pre-v8 archive decode, archived death-selection definitions, Sol'etos (one and both halves), deck-transform Patches, Malorne death selection and replay, full-board Diamond Spellstone, three additional Deathrattle consumers, Da Undatakah skips granted Deathrattles, composed history enrollment, copied cost transform, held-cost aura ordering, superseded queued additions, Togwaggle deck swap, Keymaster Alabaster explicit cost");
    }

    private static void PoisonSeeds()
    {
        foreach (var (friendly, enemy) in new[] { (0, 3), (2, 0), (2, 3) })
        {
            var game = QuestLifecycleProof.Fixture();
            var p = game.Player1;
            for (int i = 0; i < friendly; i++) Summon(p, "CS2_182");
            for (int i = 0; i < enemy; i++) Summon(p.Opponent, "CS2_120");
            Play(game, p, "FP1_019");
            foreach (var (owner, count) in new[] { (p, friendly), (p.Opponent, enemy) })
                Core2026Proof.Check(owner.BoardZone.Count == count && owner.BoardZone.All(m =>
                    m.Card.Id == "FP1_019t" && m.AttackDamage == 2 && m.Health == 2),
                    $"Poison Seeds {friendly}/{enemy}: each side gets one Treant per destroyed minion");
        }

        foreach (bool creeperFirst in new[] { false, true })
        {
            var game = QuestLifecycleProof.Fixture();
            var p = game.Player1;
            End(game);
            Play(game, p.Opponent, creeperFirst ? "FP1_002" : "GVG_076");
            Play(game, p.Opponent, creeperFirst ? "GVG_076" : "FP1_002");
            while (!p.Opponent.BoardZone.IsFull) Summon(p.Opponent, "CS2_182");
            End(game);
            Play(game, p, "FP1_019");
            Core2026Proof.Check(p.BoardZone.IsEmpty && p.Opponent.BoardZone.IsFull
                && p.Opponent.BoardZone.Count(m => m.Card.Id == "FP1_019t" && m.Health == 2) == (creeperFirst ? 7 : 5)
                && p.Opponent.BoardZone.Count(m => m.Card.Id == "FP1_002t" && m.Health == 1) == (creeperFirst ? 0 : 2),
                $"Poison Seeds: full enemy board, Creeper played first={creeperFirst}");
        }
    }

    // The shared death-resolution phase serializes sibling Deathrattles whichever clear caused the deaths: under
    // Twisting Nether the Creeper's Spiders must already stand on the board when the Sheep explodes (review 2, #10).
    private static void TwistingNetherDeathrattleOrder()
    {
        foreach (bool creeperFirst in new[] { false, true })
        {
            var game = QuestLifecycleProof.Fixture();
            var p = game.Player1;
            End(game);
            Play(game, p.Opponent, creeperFirst ? "FP1_002" : "GVG_076");
            Play(game, p.Opponent, creeperFirst ? "GVG_076" : "FP1_002");
            while (!p.Opponent.BoardZone.IsFull) Summon(p.Opponent, "CS2_182");
            End(game);
            Play(game, p, "EX1_312");
            Core2026Proof.Check(creeperFirst
                    ? p.Opponent.BoardZone.IsEmpty
                    : p.Opponent.BoardZone.Count == 2 && p.Opponent.BoardZone.All(m => m.Card.Id == "FP1_002t"),
                $"Twisting Nether: Creeper played first={creeperFirst}, the shared phase orders the Deathrattles like Poison Seeds");
        }
    }

    // A deck card transformed into Patches must arm Patches' deck trigger (review 2, #1).
    private static void DeckPatchesTransformTrigger()
    {
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        int deckSize = p.DeckZone.Count;
        var top = p.DeckZone.TopCard;
        Core2026Proof.Check(Generic.ChangeEntityBlock(p, top, Cards.FromId("CFM_637"), false) == top
            && top.Card.Id == "CFM_637" && top.Zone == p.DeckZone && p.DeckZone.Count == deckSize,
            "a deck card transforms into Patches and stays in the deck");
        Play(game, p, "CS2_146");
        var patches = p.BoardZone.SingleOrDefault(m => m.Card.Id == "CFM_637");
        Core2026Proof.Check(patches != null && !p.DeckZone.Any(c => c.Card.Id == "CFM_637"),
            "playing the friendly Pirate summons the transformed Patches from the deck");
    }

    // Every death-history selection must see Malorne's death even though its body left the graveyard again
    // (review 2, findings 2, 3, 4, 11, 12) and every such card is enrolled as a history consumer (#13).
    private static void MalorneDeathSelection()
    {
        foreach (string id in new[] {
            "FP1_013", "EX1_190", "BRM_017", "KAR_204", "DAL_721", "DAL_724", "GIL_571", "BOT_912",
            "ICC_825", "TRL_566", "LOOT_507", "LOOT_507t", "LOOT_507t2", "OG_133", "LOOT_187", "ICC_213",
            "CFM_621t37", "CFM_621t38", "CFM_621t39", "TIME_620", "ICC_098", "EDR_892", "TRL_537" })
        {
            var fixture = QuestLifecycleProof.Fixture();
            Core2026Proof.Check(!fixture.HistoryFacts.HasConsumers, "fixture starts without history consumers");
            Add(fixture.Player1, id);
            Core2026Proof.Check(fixture.HistoryFacts.HasConsumers, id + " enrolls when admitted to the game");
        }

        // Kel'Thuzad returns Malorne at the end of the turn it died in (#3).
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        int deckSize = p.DeckZone.Count;
        Summon(p, "FP1_013");
        var malorne = Summon(p, "GVG_035");
        Kill(game, malorne);
        Core2026Proof.Check(p.DeckZone.Count == deckSize + 1 && p.GraveyardZone.IsEmpty,
            "fixture: Malorne died this turn and left the graveyard empty");
        End(game);
        var returned = p.BoardZone.SingleOrDefault(m => m.Card.Id == "GVG_035");
        Core2026Proof.Check(returned != null && returned.Id != malorne.Id && returned.AttackDamage == 9 && returned.Health == 7
            && p.DeckZone.Count == deckSize + 1,
            "Kel'Thuzad summons a fresh Malorne from the recorded death while the original stays in the deck");

        // Revenge of the Wild stays playable and returns Malorne (#2).
        game = QuestLifecycleProof.Fixture();
        p = game.Player1;
        var revenge = Add(p, "TRL_566");
        Core2026Proof.Check(!p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == revenge.Id),
            "Revenge of the Wild is not playable before a friendly Beast died this turn");
        malorne = Summon(p, "GVG_035");
        Kill(game, malorne);
        Core2026Proof.Check(p.GraveyardZone.IsEmpty && p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == revenge.Id),
            "holding Revenge of the Wild after Malorne's death enumerates options without crashing and is playable");
        PlayEntity(game, p, revenge);
        Core2026Proof.Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == "GVG_035"
            && p.BoardZone[0].AttackDamage == 9 && p.BoardZone[0].Health == 7,
            "Revenge of the Wild returns the Beast that died this turn from the recorded death");

        // Lesser Diamond Spellstone resurrects Malorne from the recorded death (#4).
        game = QuestLifecycleProof.Fixture();
        p = game.Player1;
        malorne = Summon(p, "GVG_035");
        var creeper = Summon(p, "FP1_002");
        Kill(game, malorne);
        Kill(game, Summon(p, "GVG_035"));
        Kill(game, creeper);
        Core2026Proof.Check(p.GraveyardZone.Count == 1 && p.GraveyardZone[0].Card.Id == "FP1_002",
            "fixture: only the Creeper body is in the graveyard");
        Play(game, p, "LOOT_507");
        Core2026Proof.Check(p.BoardZone.Count == 4
            && p.BoardZone.Count(m => m.Card.Id == "GVG_035") == 1 && p.BoardZone.Single(m => m.Card.Id == "GVG_035").AttackDamage == 9
            && p.BoardZone.Single(m => m.Card.Id == "GVG_035").Health == 7
            && p.BoardZone.Count(m => m.Card.Id == "FP1_002") == 1
            && p.BoardZone.Count(m => m.Card.Id == "FP1_002t") == 2,
            "Lesser Diamond Spellstone resurrects two different friendly minions, Malorne included");

        // Witching Hour needs the recorded Beast death to be playable at all (#12).
        game = QuestLifecycleProof.Fixture();
        p = game.Player1;
        var witching = Add(p, "GIL_571");
        Core2026Proof.Check(!p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == witching.Id),
            "Witching Hour is not playable without a friendly Beast death this game");
        Kill(game, Summon(p.Opponent, "CS2_182"));
        Core2026Proof.Check(!p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == witching.Id),
            "an enemy death does not make Witching Hour playable");
        malorne = Summon(p, "GVG_035");
        Kill(game, malorne);
        Core2026Proof.Check(p.GraveyardZone.IsEmpty && p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == witching.Id),
            "Malorne's recorded death makes Witching Hour playable with an empty graveyard");
        PlayEntity(game, p, witching);
        Core2026Proof.Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == "GVG_035"
            && p.BoardZone[0].AttackDamage == 9 && p.BoardZone[0].Health == 7,
            "Witching Hour summons a random friendly Beast that died, Malorne included");

        // N'Zoth selects its Deathrattle minions from the recorded deaths (#11).
        game = QuestLifecycleProof.Fixture();
        p = game.Player1;
        malorne = Summon(p, "GVG_035");
        creeper = Summon(p, "FP1_002");
        var plain = Summon(p, "CS2_182");
        Kill(game, malorne);
        Kill(game, creeper);
        Kill(game, plain);
        Play(game, p, "OG_133");
        Core2026Proof.Check(p.BoardZone.Count == 5
            && p.BoardZone.Count(m => m.Card.Id == "OG_133") == 1
            && p.BoardZone.Count(m => m.Card.Id == "GVG_035") == 1
            && p.BoardZone.Single(m => m.Card.Id == "GVG_035").AttackDamage == 9
            && p.BoardZone.Single(m => m.Card.Id == "GVG_035").Health == 7
            && p.BoardZone.Count(m => m.Card.Id == "FP1_002") == 1
            && p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 0
            && p.BoardZone.Count(m => m.Card.Id == "FP1_002t") == 2,
            "N'Zoth summons the friendly Deathrattle minions that died this game, Malorne included, not the plain one");

        Core2026Proof.Check(!p.SetasideZone.Any(m => m.Card.Id == "GVG_035"),
            "N'Zoth leaves no placeholder for a departed Malorne");

        // Twilight's Call summons 1/1 copies of friendly Deathrattle minions that died, Malorne included (#11).
        game = QuestLifecycleProof.Fixture();
        p = game.Player1;
        malorne = Summon(p, "GVG_035");
        creeper = Summon(p, "FP1_002");
        Kill(game, malorne);
        Kill(game, creeper);
        Play(game, p, "LOOT_187");
        Core2026Proof.Check(p.BoardZone.Count == 4
            && p.BoardZone.Count(m => m.Card.Id == "GVG_035") == 1 && p.BoardZone.Single(m => m.Card.Id == "GVG_035").AttackDamage == 1
            && p.BoardZone.Single(m => m.Card.Id == "GVG_035").Health == 1
            && p.BoardZone.Count(m => m.Card.Id == "FP1_002") == 1
            && p.BoardZone.Count(m => m.Card.Id == "FP1_002t") == 2,
            "Twilight's Call summons 1/1 copies of two friendly Deathrattle minions that died, Malorne included");
        Core2026Proof.Check(!p.SetasideZone.Any(m => m.Card.Id == "GVG_035"),
            "Twilight's Call leaves no placeholder for a departed Malorne");

        Kill(game, p.BoardZone.Single(m => m.Card.Id == "GVG_035"));
        while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
        Play(game, p, "LOOT_187");
        Core2026Proof.Check(!p.SetasideZone.Any(m => m.Card.Id == "GVG_035") && p.BoardZone.IsFull,
            "Twilight's Call creates no placeholder when the chosen deaths cannot fit");
    }

    private static void FullBoardDiamondSpellstone()
    {
        var game = QuestLifecycleProof.Fixture();
        var owner = game.Player1;
        var spellstone = Add(owner, "LOOT_507");
        Kill(game, Summon(owner, "EX1_165"));
        while (!owner.BoardZone.IsFull) Summon(owner, "CS2_182");
        int entities = game.IdEntityDic.Count;
        int setaside = owner.SetasideZone.Count;
        PlayEntity(game, owner, spellstone);
        Core2026Proof.Check(owner.BoardZone.IsFull && game.IdEntityDic.Count == entities && owner.SetasideZone.Count == setaside,
            "Diamond Spellstone on a full board creates no zoneless minion or set-aside Choose One entities");
    }

    private static void ReplayedMalorneDeathrattle()
    {
        var game = QuestLifecycleProof.Fixture();
        var owner = game.Player1;
        var malorne = Summon(owner, "GVG_035");
        Kill(game, malorne);
        PlayEntity(game, owner, Generic.Draw(owner, malorne));
        malorne.Silence();
        Kill(game, malorne);

        var deaths = game.HistoryFacts.Query.Deaths().Where(death => death.EntityId == malorne.Id).ToArray();
        Core2026Proof.Check(deaths.Length == 2 && deaths[0].HadDeathrattle && !deaths[1].HadDeathrattle
            && malorne.Zone == owner.GraveyardZone, "the same Malorne dies once with Deathrattle and once silenced");
        foreach (var fixture in new[] { game, Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            owner = fixture.Player1;
            Play(fixture, owner, "OG_133");
            Core2026Proof.Check(owner.BoardZone.Count(m => m.Card.Id == "GVG_035" && m.HasDeathrattle) == 1
                && owner.BoardZone.Count(m => m.Card.Id == "GVG_035") == 1
                && !owner.SetasideZone.Any(m => m.Card.Id == "GVG_035"),
                "N'Zoth resurrects only the qualifying Malorne death, including after snapshot load");
        }
    }

    private static void RemainingDeathrattleConsumers()
    {
        foreach (string id in new[] { "ICC_098", "EDR_892", "TRL_537" })
        {
            var game = QuestLifecycleProof.Fixture();
            var owner = game.Player1;
            var malorne = Summon(owner, "GVG_035");
            Kill(game, malorne);
            Core2026Proof.Check(malorne.Zone == owner.DeckZone && !owner.GraveyardZone.Contains(malorne),
                "Malorne has left the graveyard before " + id + " selects a death");

            var consumer = (Minion)Play(game, owner, id);
            switch (id)
            {
                case "ICC_098":
                    Core2026Proof.Check(owner.HandZone.Count(m => m.Card == malorne.Card) == 1,
                        "Tomb Lurker adds the departed Malorne to hand");
                    break;
                case "EDR_892":
                    Kill(game, consumer);
                    Core2026Proof.Check(owner.BoardZone.Count(m => m.Card == malorne.Card) == 2,
                        "Ferocious Felbat resurrects and copies the departed Malorne");
                    break;
                case "TRL_537":
                    Core2026Proof.Check(consumer.AppliedEnchantments.Single(e => e.Card.Id == "TRL_537e").CapturedCard == malorne.Card,
                        "Da Undatakah captures the departed Malorne's Deathrattle");
                    Kill(game, consumer);
                    Core2026Proof.Check(consumer.Zone == owner.DeckZone, "Da Undatakah executes Malorne's Deathrattle");
                    break;
            }
            Core2026Proof.Check(malorne.Zone == owner.DeckZone && !owner.SetasideZone.Any(m => m.Card == malorne.Card),
                id + " leaves the original in deck and creates no placeholder");
        }
    }

    private static void UndatakahSkipsGrantedDeathrattle()
    {
        var game = QuestLifecycleProof.Fixture();
        var owner = game.Player1;
        var ogre = Summon(owner, "CS2_200");
        Play(game, owner, "EX1_158");
        Kill(game, ogre);
        Core2026Proof.Check(game.HistoryFacts.Query.FriendlyDeathrattles(owner.Id).Single().EntityId == ogre.Id,
            "Soul of the Forest counts as a Deathrattle on Boulderfist Ogre's recorded death");
        var malorne = Summon(owner, "GVG_035");
        Kill(game, malorne);
        var undatakah = (Minion)Play(game, owner, "TRL_537");
        Core2026Proof.Check(undatakah.AppliedEnchantments.Single(e => e.Card.Id == "TRL_537e").CapturedCard == malorne.Card,
            "Da Undatakah captures Malorne and skips Boulderfist Ogre's granted Deathrattle");
        Kill(game, undatakah);
        Core2026Proof.Check(undatakah.Zone == owner.DeckZone, "Da Undatakah executes Malorne's Deathrattle without a null task");
    }

    private static void ComposedHistoryEnrollment()
    {
        foreach (string id in new[] { "GVG_035", "AT_041", "GIL_577" })
        {
            var fresh = QuestLifecycleProof.Fixture();
            Core2026Proof.Check(!fresh.HistoryFacts.HasConsumers, "fresh game has no history consumers");
            Entity.FromCard(fresh.Player1, Cards.FromId(id), zone: fresh.Player1.HandZone);
            Core2026Proof.Check(fresh.HistoryFacts.HasConsumers, id + " enrolls history on admission");
        }

        var ichor = Cards.FromId("CFM_621t37");
        var ingredient = Cards.FromId("CFM_621t10");
        var potionBase = Cards.FromId("CFM_621t11");
        foreach (var definition in new[] {
            Card.CreateKazakusPotion(potionBase, ichor, ingredient, modifyTags: true),
            Card.CreateKazakusPotion(potionBase, ingredient, ichor, modifyTags: true),
            GeneratedDefinitionRules.Creation(Cards.FromId("NEW1_023"), Cards.FromId("FP1_013")) })
        {
            var fresh = QuestLifecycleProof.Fixture();
            Core2026Proof.Check(!fresh.HistoryFacts.HasConsumers, "fresh game has no history consumers");
            Entity.FromCard(fresh.Player1, definition, zone: fresh.Player1.HandZone);
            Core2026Proof.Check(fresh.HistoryFacts.HasConsumers, definition.Id + " enrolls history on admission into a fresh game");
        }

        foreach (var potion in new[] { GeneratedDefinitionRules.Potion(ichor, ingredient),
            GeneratedDefinitionRules.Potion(ingredient, ichor) })
        {
            var game = QuestLifecycleProof.Fixture();
            var owner = game.Player1;
            var minion = Summon(owner, "CS2_182");
            Kill(game, minion);
            Core2026Proof.Check(!game.HistoryFacts.HasConsumers && potion.ConsumesHistory,
                "Ichor of Undeath marks either ingredient order as a history consumer");
            var spell = Entity.FromCard(owner, potion, zone: owner.HandZone);
            Core2026Proof.Check(game.HistoryFacts.HasConsumers, "admitting the composed potion enrolls history");
            PlayEntity(game, owner, spell);
            Core2026Proof.Check(owner.BoardZone.Count(m => m.Card == minion.Card) == 1,
                "the composed potion resurrects the departed minion");
        }
    }

    private static void CopiedCostTransform()
    {
        foreach (bool assigned in new[] { false, true })
        {
            var game = QuestLifecycleProof.Fixture();
            var owner = game.Player1;
            var yeti = Add(owner, "CS2_182");
            if (assigned) yeti.Cost = 4;
            Effects.ReduceCost(1).ApplyTo(yeti);
            var copy = Generic.Copy(owner, owner.Hero, yeti, Zone.HAND);
            Core2026Proof.Check(yeti.Cost == 3 && copy.Cost == 3, "the copy keeps the discounted Chillwind Yeti cost");
            var ogre = Cards.FromId("CS2_200");
            foreach (var held in new[] { yeti, copy })
                Core2026Proof.Check(Generic.ChangeEntityBlock(owner, held, ogre, false).Cost == (assigned ? 3 : 5),
                    "both Boulderfist Ogres rebase the -1 discount and retain any explicit assignment");
        }
    }

    // Khadgar's Scrying Orb must discount cards Small Backpacks drew in the same Start of Game window, whichever
    // treasure resolves first (review 2, #7).
    private static void HeldCostAuraOrdering()
    {
        foreach (string[] loadout in new[] { new[] { "LOOTA_824", "LOOTA_804" }, new[] { "LOOTA_804", "LOOTA_824" } })
        {
            var game = new Game(new SabberStoneCore.Config.GameConfig {
                StartPlayer = 1, Player1HeroClass = SabberStoneCore.Enums.CardClass.MAGE,
                Player2HeroCard = Cards.FromId("LOOTA_BOSS_42h"), Player2HeroClass = SabberStoneCore.Enums.CardClass.SHAMAN,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_029"), 12).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_120"), 12).ToList(),
                Shuffle = false, SkipMulligan = true, History = true, RandomSeed = 11, SkipCoin = true,
                Player1Loadout = loadout });
            game.StartGame();
            var p = game.Player1;
            Core2026Proof.Check(p.HandZone.Concat(p.DeckZone).Any() && p.HandZone.Concat(p.DeckZone).All(c => c.Cost == 3),
                $"Orb before Backpacks={loadout[0] == "LOOTA_824"}: every Fireball in hand and deck costs 3");
            var drawn = p.HandZone.First();
            PlayEntity(game, p, drawn, p.Opponent.Hero);
            Core2026Proof.Check(p.UsedMana == 3, "the drawn Fireball charges 3 in both loadout orders");
        }
    }

    // A card added to the deck and transformed twice before the aura update keeps the discount on the entity that
    // now owns its id, in the live game and in CloneExact alike (review 2, #6).
    private static void HeldCostAuraSupersededTransform()
    {
        var orb = new Game(new SabberStoneCore.Config.GameConfig {
            StartPlayer = 1, Player1HeroClass = SabberStoneCore.Enums.CardClass.MAGE,
            Player2HeroCard = Cards.FromId("LOOTA_BOSS_42h"), Player2HeroClass = SabberStoneCore.Enums.CardClass.SHAMAN,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_029"), 12).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_120"), 12).ToList(),
            Shuffle = false, SkipMulligan = true, History = true, RandomSeed = 11, SkipCoin = true,
            Player1Loadout = new[] { "LOOTA_824" } });
        orb.StartGame();
        var owner = orb.Player1;
        var fireball = owner.DeckZone.AddGenerated(Cards.FromId("CS2_029"), owner.Hero);
        var yeti = Generic.ChangeEntityBlock(owner, fireball, Cards.FromId("CS2_182"), false);
        var back = Generic.ChangeEntityBlock(owner, yeti, Cards.FromId("CS2_029"), false);
        Core2026Proof.Check(back.Card.Id == "CS2_029" && back.Zone == owner.DeckZone && back != fireball,
            "fixture: the queued deck addition was superseded by a transform and its reversal");
        var clone = orb.CloneExact();
        foreach (var game in new[] { orb, clone })
        {
            var p = game.Player1;
            game.AuraUpdate();
            Core2026Proof.Check(p.DeckZone.Single(c => c.Id == back.Id).Cost == 3 && p.DeckZone.All(c => c.Cost == 3),
                "the pending aura addition lands on the live entity that owns the id");
        }
    }

    // King Togwaggle's deck swap must not carry the Orb's zone registrations or discounts across controllers (#8).
    private static void TogwaggleDeckSwap()
    {
        var game = new Game(new SabberStoneCore.Config.GameConfig {
            StartPlayer = 1, Player1HeroClass = SabberStoneCore.Enums.CardClass.MAGE,
            Player2HeroCard = Cards.FromId("LOOTA_BOSS_42h"), Player2HeroClass = SabberStoneCore.Enums.CardClass.SHAMAN,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_029"), 12).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_029"), 12).ToList(),
            Shuffle = false, SkipMulligan = true, History = true, RandomSeed = 11, SkipCoin = true,
            Player1Loadout = new[] { "LOOTA_824" } });
        game.StartGame();
        var p = game.Player1;
        var op = p.Opponent;
        var mine = p.DeckZone.ToArray();
        Core2026Proof.Check(mine.All(c => c.Cost == 3) && op.DeckZone.All(c => c.Cost == 4),
            "fixture: the Orb discounts its owner's deck Fireballs to 3, the opponent's stay 4");
        Play(game, p, "LOOT_541");
        game.AuraUpdate();
        Core2026Proof.Check(op.DeckZone.Any(c => mine.Contains(c)) && p.DeckZone.All(c => !mine.Contains(c)),
            "fixture: the decks actually swapped");
        Core2026Proof.Check(p.DeckZone.All(c => c.Cost == 3),
            "after the swap the Orb owner's received deck is discounted");
        Core2026Proof.Check(op.DeckZone.Where(c => mine.Contains(c)).All(c => c.Cost == 4),
            "the opponent's swapped-in Fireballs do not inherit the Orb discount");
        var drawn = Generic.Draw(p, p.DeckZone.TopCard);
        game.AuraUpdate();
        PlayEntity(game, p, drawn, op.Hero);
        Core2026Proof.Check(p.UsedMana == 3, "the Orb owner pays 3 for a Fireball drawn from the swapped deck");
    }

    // Keymaster Alabaster's 1-cost copy keeps its explicit cost across the copy's own retained hand transform (#9).
    private static void KeymasterAlabasterExplicitCost()
    {
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        var op = p.Opponent;
        Summon(p, "CORE_SCH_717");
        var scoutCard = Cards.FromId("CATA_552");
        Core2026Proof.Check(Generic.ChangeEntityBlock(op, op.DeckZone.TopCard, scoutCard, false).Card == scoutCard,
            "fixture: the opponent's top deck card is an Ebonscale Scout");
        var drawnScout = Generic.Draw(op);
        Core2026Proof.Check(drawnScout.Card == scoutCard && drawnScout.Zone == op.HandZone,
            "fixture: the opponent drew the Scout");
        var copy = p.HandZone.FirstOrDefault(c => c.Card == scoutCard);
        Core2026Proof.Check(copy != null && copy.Cost == 1 && copy.Zone == p.HandZone,
            "Keymaster Alabaster puts a 1-cost copy of the drawn card in its owner's hand");
        Play(game, p, "NEW1_023");
        var transformed = p.HandZone.FirstOrDefault(c => c.Id == copy.Id);
        Core2026Proof.Check(transformed != null && transformed.Card.Id == "CATA_552t" && transformed.Cost == 1,
            "the transformed Scout retains the 1-cost assignment");
        PlayEntity(game, p, transformed, Summon(p.Opponent, "CS2_182"));
        Core2026Proof.Check(p.UsedMana == 1, "the transformed copy still charges 1");

        var fireball = Add(p, "CS2_029");
        fireball.Cost = fireball.Card.Cost;
        var clone = game.CloneExact();
        foreach (var fixture in new[] { game, clone })
        {
            IPlayable held = fixture.IdEntityDic[fireball.Id];
            var ogre = Generic.ChangeEntityBlock(held.Controller, held, Cards.FromId("CS2_200"), false);
            Core2026Proof.Check(ogre.Cost == 4, "an explicit assignment equal to printed cost survives a type change");
        }
    }

    private static void ArchivedDeathSelectionDefinitions()
    {
        foreach (var (cardId, deathrattle, powerField) in new[] {
            ("GIL_571", false, "<PowerTask>k__BackingField"),
            ("ICC_825", true, "<DeathrattleTask>k__BackingField") })
        {
            string key = $"card/{cardId}/v1/<Power>k__BackingField/{powerField}/_tasks/1/_selfConditions/1/_function";
            var archived = ReadV7Definition(cardId, deathrattle ? 3 : 9, writer =>
            {
                WriteRecipe(writer, nameof(FilterStackTask));
                WriteNulls(writer, 3); // IsTrigger, State, relation predicates
                writer.Write((byte)4); // Array collection
                writer.Write(-1);
                writer.Write(19); // SelfCondition
                writer.Write(1);
                WriteObject(writer, 19);
                writer.Write((byte)5); // Definition callback
                writer.Write(1);
                writer.Write(key);
                WriteNulls(writer, 2); // Callback owner, entity selector
            });
            var game = QuestLifecycleProof.Fixture();
            var owner = game.Player1;
            var beast = Summon(owner, "GVG_035");
            var nonBeast = Summon(owner, "CS2_182");
            var stack = new TaskStack { Playables = new List<IPlayable> { beast, nonBeast } };
            var task = deathrattle ? archived.Power.DeathrattleTask : archived.Power.PowerTask;
            task.Process(game, owner, beast, null, stack);
            Core2026Proof.Check(archived.Id == cardId && stack.Playables.SequenceEqual(new[] { beast }),
                cardId + " decodes its historical Beast callback and preserves its predicate");

            var live = SnapshotCodec.DecodeDefinition(SnapshotCodec.EncodeDefinition(Cards.FromId(cardId), detached: true));
            Core2026Proof.Check((deathrattle ? live.Power.DeathrattleTask : live.Power.PowerTask) is CustomTask,
                cardId + " live death selection also round-trips");
        }

        const string power = "/<Power>k__BackingField/<PowerTask>k__BackingField";
        const string upgrade = "/<Power>k__BackingField/<Trigger>k__BackingField/SingleTask/_tasks/5/_taskToDo/_tasks/1/_card";
        foreach (var (cardId, key) in new[] {
            ("OG_133", "card/OG_133/v1" + power + "/_tasks/1/_selfConditions/1/_function"),
            ("LOOT_187", "card/LOOT_187/v1" + power + "/_tasks/1/_selfConditions/1/_function") })
        {
            var archived = ReadV7Definition(cardId, 9, writer =>
            {
                WriteRecipe(writer, nameof(FilterStackTask));
                WriteNulls(writer, 3);
                writer.Write((byte)4); // SelfCondition array
                writer.Write(-1);
                writer.Write(19);
                writer.Write(1);
                WriteObject(writer, 19);
                WriteDefinitionCallback(writer, key);
                WriteNulls(writer, 1); // Entity selector
            });
            var game = QuestLifecycleProof.Fixture();
            var owner = game.Player1;
            var source = Summon(owner, "CS2_182");
            var dead = Summon(owner, "FP1_002");
            Kill(game, dead);
            var stack = new TaskStack { Playables = new List<IPlayable> { source, dead } };
            archived.Power.PowerTask.Process(game, owner, source, null, stack);
            Core2026Proof.Check(archived.Id == cardId && stack.Playables.SequenceEqual(new[] { dead }),
                cardId + " decodes and runs the historical destroyed-minion predicate");
        }

        string path = "card/LOOT_507/v1";
        int count = 2;
        foreach (string id in new[] { "LOOT_507", "LOOT_507t", "LOOT_507t2" })
        {
            string key = path + power + "/_tasks/1/<Function>k__BackingField";
            var archived = ReadV7Definition(id, 9, writer =>
            {
                WriteRecipe(writer, nameof(FuncPlayablesTask));
                WriteNulls(writer, 2);
                WriteDefinitionCallback(writer, key);
            });
            var game = QuestLifecycleProof.Fixture();
            var owner = game.Player1;
            var stack = new TaskStack { Playables = new List<IPlayable>() };
            foreach (string deadId in new[] { "CS2_182", "CS2_200", "CS2_231", "CS2_171" })
            {
                var minion = Summon(owner, deadId);
                Kill(game, minion);
                stack.Playables.Add(minion);
            }
            archived.Power.PowerTask.Process(game, owner, owner.Hero, null, stack);
            Core2026Proof.Check(archived.Id == id && stack.Playables.Count == count && stack.Playables.All(m => !m.ToBeDestroyed),
                id + " decodes its historical callback and selects the rank's number of fresh minions");
            path += upgrade;
            count++;
        }
    }

    private static void PreV8LocationArchiveDecode()
    {
        var card = ReadV7Definition("FIR_907", 7, writer =>
        {
            WriteObject(writer, 47); // LocationActivation
            writer.Write((byte)1); // Scalar
            writer.Write(400); // Boolean
            writer.Write(false); // RequiresFreeSlot is the first field in v7.
            writer.Write((byte)1);
            writer.Write(48); // LocationTargetKind
            writer.Write(1L); // Minion
            WriteNulls(writer, 1); // TargetCondition
            WriteRecipe(writer, nameof(FlagTask));
            WriteNulls(writer, 4); // IsTrigger, State, check flag, nested task
        });
        var activation = card.Power.LocationActivation;
        Core2026Proof.Check(card.Id == "FIR_907" && activation?.Task is FlagTask
            && activation.Target == LocationTargetKind.Minion && !activation.RequiresFreeSlot
            && !activation.ClearsSlotBeforeFinalEffect,
            "a v7 location archive decodes with slot clearing disabled");
    }

    // Published v7 field order and wire IDs, independent of the current definition writer and field walker.
    private static Card ReadV7Definition(string id, int powerFieldIndex, Action<BinaryWriter> writePowerField)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)255);
        writer.Write((byte)255);
        writer.Write((byte)7);
        WriteObject(writer, 121); // Card
        WriteNulls(writer, 24); // Card fields before Id
        writer.Write((byte)1); // Scalar
        writer.Write(417); // String
        writer.Write(id);
        WriteNulls(writer, 13); // Card fields between Id and Power
        WriteObject(writer, 50); // Power
        WriteNulls(writer, powerFieldIndex);
        writePowerField(writer);
        WriteNulls(writer, 12 - powerFieldIndex); // Remaining Power fields
        WriteNulls(writer, 21); // Remaining Card fields
        return SnapshotCodec.DecodeDefinition(Convert.ToBase64String(stream.ToArray()));
    }

    private static void WriteObject(BinaryWriter writer, int typeId)
    {
        writer.Write((byte)3);
        writer.Write(typeId);
    }

    private static void WriteRecipe(BinaryWriter writer, string task)
    {
        writer.Write((byte)7);
        writer.Write($"legacy-task/{task}/v1");
    }

    private static void WriteDefinitionCallback(BinaryWriter writer, string key)
    {
        writer.Write((byte)5);
        writer.Write(1);
        writer.Write(key);
        WriteNulls(writer, 1); // Definition callbacks have no runtime owner.
    }

    private static void WriteNulls(BinaryWriter writer, int count) => writer.Write(new byte[count]);

    private static void DragonSoul()
    {
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        var weapon = Play(game, p, "LOOT_209");
        var yeti = Summon(p, "CS2_182");
        Play(game, p, "CS2_008", p.Opponent.Hero);
        Play(game, p, "CS2_008", p.Opponent.Hero);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2 && p.BoardZone.Count == 1, "Dragon Soul waits for three spells");
        End(game);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "Dragon Soul resets at turn end");
        Play(game, p.Opponent, "CS2_008", p.Hero);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "Dragon Soul ignores opponent spells");
        End(game);

        for (int turn = 1; turn <= 2; turn++)
        {
            int before = p.BoardZone.Count;
            Play(game, p, "CS2_008", p.Opponent.Hero);
            Play(game, p, "CS2_008", p.Opponent.Hero);
            Core2026Proof.Check(p.BoardZone.Count == before, "Dragon Soul has no carry-over between turns");
            Play(game, p, "CFM_614");
            var dragon = p.BoardZone.Last();
            Core2026Proof.Check(p.BoardZone.Count == before + 1 && yeti.AttackDamage == 4 + turn && yeti.Health == 5 + turn
                && dragon.Card.Id == "LOOT_209t" && dragon.AttackDamage == 5 && dragon.Health == 5,
                "Dragon Soul summons a fresh 5/5 after the third spell buffs the existing board");
            End(game);
            End(game);
        }

        while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
        for (int i = 0; i < 3; i++) Play(game, p, "CS2_008", p.Opponent.Hero);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && weapon[GameTag.CUSTOM_KEYWORD_EFFECT] == 0
            && p.BoardZone.Count(m => m.Card.Id == "LOOT_209t") == 2, "Dragon Soul resets both counters on a full board");
        Kill(game, yeti);
        for (int i = 0; i < 3; i++) Play(game, p, "CS2_008", p.Opponent.Hero);
        Core2026Proof.Check(p.BoardZone.IsFull && p.BoardZone.Last().Card.Id == "LOOT_209t"
            && p.BoardZone.Last().AttackDamage == 5 && p.BoardZone.Last().Health == 5
            && weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && weapon[GameTag.CUSTOM_KEYWORD_EFFECT] == 0,
            "Dragon Soul summons a 5/5 after opening a slot and casting three more spells in the same turn");
    }

    private static void LocationDefinitionCompatibility()
    {
        var legacy = Cards.FromId("FIR_907").Clone();
        legacy.Power = new Power { LocationActivation = new LocationActivation {
            Task = legacy.Power.LocationActivation.Task,
            Target = LocationTargetKind.Minion,
            RequiresFreeSlot = true
        } };
        string legacyEncoded = SnapshotCodec.EncodeDefinition(legacy, detached: true);
        byte[] legacyRaw = Convert.FromBase64String(legacyEncoded);
        Core2026Proof.Check(!(legacyRaw.Length >= 3 && legacyRaw[0] == 255 && legacyRaw[1] == 255 && legacyRaw[2] == 8),
            "default ClearsSlotBeforeFinalEffect keeps pre-v8 definition wire format");
        var decodedLegacy = SnapshotCodec.DecodeDefinition(legacyEncoded);
        var legacyActivation = decodedLegacy.Power.LocationActivation;
        Core2026Proof.Check(decodedLegacy.Id == "FIR_907" && legacyActivation.Target == LocationTargetKind.Minion
            && legacyActivation.RequiresFreeSlot && legacyActivation.Task != null
            && !legacyActivation.ClearsSlotBeforeFinalEffect
            && SnapshotCodec.EncodeDefinition(decodedLegacy, detached: true) == legacyEncoded,
            "pre-v8 LocationActivation decodes Target/RequiresFreeSlot cleanly and defaults ClearsSlotBeforeFinalEffect to false");

        foreach (var loc in Cards.All.Where(c => c.Power?.LocationActivation != null
            && !c.Power.LocationActivation.ClearsSlotBeforeFinalEffect))
        {
            string encoded = SnapshotCodec.EncodeDefinition(loc, detached: true);
            byte[] raw = Convert.FromBase64String(encoded);
            Core2026Proof.Check(!(raw.Length >= 3 && raw[0] == 255 && raw[1] == 255 && raw[2] == 8),
                loc.Id + " stays on pre-v8 definition wire format");
            var roundTrip = SnapshotCodec.DecodeDefinition(encoded);
            Core2026Proof.Check(roundTrip.Power.LocationActivation.Target == loc.Power.LocationActivation.Target
                && roundTrip.Power.LocationActivation.RequiresFreeSlot == loc.Power.LocationActivation.RequiresFreeSlot
                && !roundTrip.Power.LocationActivation.ClearsSlotBeforeFinalEffect,
                loc.Id + " pre-v8 LocationActivation round-trips cleanly");
        }

        string current = SnapshotCodec.EncodeDefinition(Cards.FromId("FIR_907"), detached: true);
        var restored = SnapshotCodec.DecodeDefinition(current);
        Core2026Proof.Check(Convert.FromBase64String(current).Take(3).SequenceEqual(new byte[] { 255, 255, 8 })
            && restored.Power.LocationActivation.ClearsSlotBeforeFinalEffect
            && !restored.Power.LocationActivation.RequiresFreeSlot && SnapshotCodec.EncodeDefinition(restored) == current,
            "version 8 preserves Amirdrassil's new final-charge slot rule");
    }

    private static void Amirdrassil()
    {
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        var location = (BoardObject)Play(game, p, "FIR_907");
        Summon(p, "CS2_182");
        int locationSlot = location.ZonePosition;

        for (int use = 1; use <= 3; use++)
        {
            if (use == 2)
                while (!p.BoardZone.IsFull) Summon(p, "CS2_182");

            var existing = p.BoardZone.Select(m => m.Id).ToHashSet();
            p.UsedMana = 6;
            int hand = p.HandZone.Count;
            int armor = p.Hero.Armor;
            int durability = location.Durability;
            var option = p.Options().SingleOrDefault(t => t is ActivateLocationTask && t.Source.Id == location.Id);
            Core2026Proof.Check(option != null && game.Process(option), $"Amirdrassil use {use} is legal");
            var summons = p.BoardZone.Where(m => !existing.Contains(m.Id)).ToArray();
            Core2026Proof.Check(summons.Length == (use == 2 ? 0 : 1)
                && summons.All(m => m.Card.Cost == use && m.ZonePosition == locationSlot + (use == 3 ? 0 : 1)),
                $"Amirdrassil use {use}: summon fits beside location or in its final slot");
            Core2026Proof.Check(p.Hero.Armor == armor + use && p.HandZone.Count == hand + use && p.UsedMana == 6 - use,
                $"Amirdrassil use {use}: armor, draw and Mana refresh scale with uses");
            Core2026Proof.Check((use == 3 || location.Durability == durability - 1) && location.Location.UsesCompleted == use,
                "Amirdrassil spends charge and advances count");
            if (use == 3)
                Core2026Proof.Check(location.Zone == p.GraveyardZone && p.BoardZone.IsFull, "Amirdrassil frees its slot for the final full-board summon");
            else
            {
                Core2026Proof.Check(location[GameTag.LOCATION_ACTION_COOLDOWN] == 1 && !LocationRules.CanActivate(p, location, null),
                    "Amirdrassil enters cooldown even when summon can't fit");
                End(game); End(game);
                Core2026Proof.Check(!LocationRules.CanActivate(p, location, null), "Amirdrassil skips next turn");
                End(game); End(game);
            }
        }
    }

    private static void Soletos()
    {
        foreach (bool history in new[] { true, false })
        foreach (bool both in new[] { false, true })
        {
            var game = QuestLifecycleProof.Fixture(history);
            var p = game.Player1;
            Play(game, p, "TLC_817");
            var firstQuest = p.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_817t");
            QuestRules.Advance(firstQuest, 4);
            var first = p.HandZone.Single();
            var health = Cards.FromId("TIME_447e2");
            var stats = Cards.FromId("JAIL_101e");
            Generic.AddEnchantmentBlock(game, health, p.Hero, first);
            Generic.AddEnchantmentBlock(game, health, p.Hero, first);
            Generic.AddEnchantmentBlock(game, stats, p.Hero, first, 3);
            Effects.SetCost(1).ApplyTo(first);
            Core2026Proof.Check(first.Cost == 1 && ((Minion)first).AttackDamage == first.Card.ATK + 3
                && ((Minion)first).Health == first.Card.Health + 7, "first half has stat and cost buffs before combining");
            int firstId = first.Id;

            game = Game.LoadSnapshot(game.SaveSnapshot());
            p = game.Player1;
            using (p.HandZone.DeferCardStateEntry())
            {
                QuestRules.Advance(p.SecretZone.ModernQuests.Single(), 4);
                if (both)
                {
                    var second = p.HandZone.Single(c => c.Id != firstId);
                    Generic.AddEnchantmentBlock(game, stats, p.Hero, second, 1, 2);
                    Effects.SetCost(2).ApplyTo(second);
                    Core2026Proof.Check(second.Cost == 2 && ((Minion)second).AttackDamage == second.Card.ATK + 1
                        && ((Minion)second).Health == second.Card.Health + 2, "second half has stat and cost buffs before combining");
                }
            }

            var combined = (Minion)p.HandZone.Single();
            Core2026Proof.Check(combined.Card.Id == "TLC_817t5" && combined.Cost == 5 && combined.AttackDamage == 8
                && combined.Health == 8 && (combined.AppliedEnchantments?.Count ?? 0) == 0,
                $"Sol'etos combines into a fresh 5-cost 8/8 (both halves buffed={both}, history={history})");
            PlayEntity(game, p, combined);
            Core2026Proof.Check(p.UsedMana == 5 && p.BoardZone.All(m => m.AttackDamage == 8 && m.Health == 8),
                "Sol'etos and its Battlecry copy enter as 8/8s after paying 5 mana");
        }
    }
}
