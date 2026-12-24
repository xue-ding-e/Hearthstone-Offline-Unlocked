using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks.SimpleTasks;
using static HK;

internal static class HeistRegressionTests
{
    [CardTest("DALA_720", "DAL_432")]
    private static void RepeatableSpellsMakeOneGhostPerPlayAndExpire()
    {
        foreach (string id in new[] { "DALA_720", "DAL_432" })
        {
            var game = H.NewGame();
            var owner = game.Player1;
            var target = id == "DAL_432" ? owner.Hero : null;
            if (target != null) Hurt(target, 10);
            var cart = H.Summon(owner, "DALA_833t");
            var minion = H.Summon(owner, Wisp);
            var original = H.Give(owner, id);
            while (!owner.HandZone.IsFull) H.Give(owner, Coin);

            H.Play(game, original, target);
            var first = Ghost(owner, original);
            int start = game.PowerHistory.Full.Count;
            H.Play(game, first, target);
            var second = Ghost(owner, first);
            H.Check(second.Id != first.Id && first.Zone == owner.GraveyardZone, id + ": fresh copy after the second play");
            if (target == null)
            {
                H.Eq(Rarity.LEGENDARY, minion.Card.Rarity, "transformed into a Legendary");
                H.Eq("DALA_833t", cart.Card.Id, "cannot transform the cart");
                H.Eq(1, game.PowerHistory.Full.Skip(start).OfType<PowerHistoryChangeEntity>().Count(e => e.Entity.Id == minion.Id),
                    "the repeat cast transforms the same minion again");
            }
            else H.Eq(28, target.Health, "healed twice");

            H.EndTurn(game);
            H.Eq(0, InHand(owner, id), id + ": ghost expires at end of turn");
            H.Eq(9, owner.HandZone.Count, id + ": other cards remain");
        }
    }

    private static IPlayable Ghost(Controller owner, IPlayable justPlayed)
    {
        H.Eq(10, owner.HandZone.Count, "ghost refills the slot vacated by the play");
        var ghost = owner.HandZone.Single(card => card.Card.Id == justPlayed.Card.Id);
        H.Eq(1, ghost[GameTag.GHOSTLY], "one ghost");
        H.Eq(justPlayed.Id, ghost[GameTag.DISPLAYED_CREATOR], "ghost comes from this play");
        return ghost;
    }

    [CardTest("LOOT_504", "LOOT_504t")]
    private static void UnstableEvolutionCreatesOnlyItsRepeatToken()
    {
        var game = H.NewGame(p1: CardClass.SHAMAN, poolFormat: GenerationFormat.Wild);
        var owner = game.Player1;
        H.Play(game, "LOOT_504", H.Summon(owner, Wisp));
        var repeat = owner.HandZone.Single();
        H.Eq("LOOT_504t", repeat.Card.Id, "the original creates one token");
        H.Play(game, repeat, owner.BoardZone.Single());
        var next = owner.HandZone.Single();
        H.Check(next.Card.Id == "LOOT_504t" && next.Id != repeat.Id, "the token renews itself once");
        H.EndTurn(game);
        H.Eq(owner.SetasideZone, next.Zone, "the unused token expires at turn end");
    }

    [CardTest("DAL_432")]
    private static void WitchsBrewCannotLeaveAGhostWhenHealingFillsTheHand()
    {
        var game = H.NewGame();
        var owner = game.Player1;
        H.Summon(owner, "CS2_235"); // Northshire Cleric draws on minion healing.
        var injured = H.Summon(owner, Yeti);
        Hurt(injured, 2);
        var brew = H.Give(owner, "DAL_432");
        while (!owner.HandZone.IsFull) H.Give(owner, Coin);
        H.Play(game, brew, injured);
        H.Eq(0, injured.Damage, "Brew heals the minion");
        H.Eq(10, owner.HandZone.Count, "Northshire draws into the last slot");
        H.Eq(1, InHand(owner, Yeti), "drawn card remains");
        H.Eq(0, InHand(owner, "DAL_432"), "no room for Brew's ghost");
        H.Eq(0, game.GhostlyCards.Count, "no ghost queued for expiry");
    }

    [CardTest("DALA_832", "DALA_832t")]
    private static void VioletPrisonReleasesInPlaceWithExplicitEffectSlots()
    {
        foreach (string id in new[] { Yeti, "GIL_803", "CS2_124" }) // ordinary, Rush, Charge
        {
            var game = H.NewGame();
            var owner = game.Player1;
            H.Summon(owner, Wisp);
            var enemy = H.Summon(game.Player2, Yeti);
            int start = game.PowerHistory.Full.Count;
            Passive(game, owner, "DALA_832");
            var prison = owner.BoardZone.Single(m => m.Card.Id == "DALA_832t");
            H.Check(prison.Untouchable, "prison starts untouchable");
            H.Eq(1, prison.ZonePosition, "prison occupies the second slot");
            var setup = game.PowerHistory.Full.Skip(start).ToList();
            int setupBlock = PrisonBlock(setup, prison.Id, 2);
            var setupTags = setup.Skip(setupBlock + 1).TakeWhile(e => e is not PowerHistoryBlockEnd)
                .OfType<PowerHistoryTagChange>().Where(tag => tag.EntityId == prison.Id).ToArray();
            foreach (var tag in new[] { GameTag.ALTERNATE_MOUSE_OVER_CARD, GameTag.ENCHANTMENT_BANNER_TEXT })
                H.Check(setupTags.Any(change => change.Tag == tag && change.Value == prison[tag] && change.Value > 0),
                    "setup publishes " + tag);

            var inside = H.Card(id);
            prison[GameTag.ALTERNATE_MOUSE_OVER_CARD] = inside.AssetId;
            prison[GameTag.ENCHANTMENT_BANNER_TEXT] = 4;
            prison[GameTag.TAG_SCRIPT_DATA_NUM_1] = inside.Cost - 1;
            start = game.PowerHistory.Full.Count;
            Round(game);

            var release = game.PowerHistory.Full.Skip(start).ToList();
            int releaseBlock = PrisonBlock(release, prison.Id, 1);
            var change = release.OfType<PowerHistoryChangeEntity>().Single(e => e.Entity.Id == prison.Id);
            H.Eq(id, change.CardId, "one change publishes the new form");
            int changeIndex = release.IndexOf(change);
            H.Check(changeIndex > releaseBlock, "identity changes inside release block");
            H.Check(release.Skip(releaseBlock + 1).TakeWhile(e => e is not PowerHistoryBlockEnd).Contains(change),
                "release block contains the identity change");
            H.Check(owner.BoardZone.GetSlot(1) == prison && prison.Card.Id == id, "same entity in the same slot");
            foreach (GameTag tag in new[] { GameTag.DORMANT, GameTag.DORMANT_VISUAL, GameTag.UNTOUCHABLE,
                GameTag.ALTERNATE_MOUSE_OVER_CARD, GameTag.ENCHANTMENT_BANNER_TEXT, GameTag.TAG_SCRIPT_DATA_NUM_1, GameTag.SCORE_VALUE_2 })
                H.Eq(0, prison[tag], id + ": cleared " + tag);

            var attacks = owner.Options().Where(option => option.Source == prison && option.Target is ICharacter)
                .Select(option => option.Target).ToArray();
            H.Eq(inside.Rush || inside.Charge, attacks.Contains(enemy), id + ": readiness against minions");
            H.Eq(inside.Charge, attacks.Contains(game.Player2.Hero), id + ": readiness against heroes");
        }
    }

    private static int PrisonBlock(System.Collections.Generic.List<IPowerHistoryEntry> history, int id, int effectIndex)
    {
        var block = history.OfType<PowerHistoryBlockStart>().Single(e =>
            e.Source == id && e.BlockType == BlockType.TRIGGER && e.EffectIndex == effectIndex);
        H.Eq(-1, block.Index, "effect slot is independent of sub-option");
        return history.IndexOf(block);
    }

    [CardTest("DALA_832")]
    private static void VioletPrisonDrawsFromTheSummonPool()
    {
        var game = H.NewGame(poolFormat: GenerationFormat.Wild);
        var hand = MatchRandomPool.For(game, PoolDestination.Hand).All;
        var summon = MatchRandomPool.For(game, PoolDestination.Summon).All;
        const GameTag colossal = (GameTag)2247;
        H.Check(hand.Any(c => c[colossal] > 0), "fixture hand pool contains Colossal bodies");
        H.Check(summon.All(c => c[colossal] == 0), "summon pool excludes Colossal bodies");

        var eligible = summon.Where(c => c.Type == CardType.MINION
            && c.ColossalAppendageIds == null && c.Cost >= 0).ToArray();
        for (int seed = 1; seed <= 16; seed++)
        {
            game = H.NewGame(poolFormat: GenerationFormat.Wild);
            var random = new Util.DeepCloneableRandom(seed);
            var ids = new[] { eligible[random.Next(eligible.Length)].AssetId, eligible[random.Next(eligible.Length)].AssetId };
            game.SetRandomSeed(seed);
            Passive(game, game.Player1, "DALA_832");
            H.Check(new[] { game.Player1, game.Player2 }.Select(owner =>
                owner.BoardZone.Single()[GameTag.ALTERNATE_MOUSE_OVER_CARD]).SequenceEqual(ids),
                "both prisons use the summon pool, seed " + seed);
        }
    }

    [CardTest("DALA_701", "DALA_701e", "DALA_708")]
    private static void TreasureGeneratorsExcludeUnimplementedTreasures()
    {
        for (int seed = 1; seed <= 32; seed++)
        {
            var game = H.NewGame(seed: seed);
            H.Give(game.Player1, "DALA_701");
            for (int shift = 0; shift < 3; shift++)
            {
                int start = game.PowerHistory.Full.Count;
                Round(game);
                var shifted = game.Player1.HandZone.Single(card => Has(card, "DALA_701e"));
                H.Check(game.PowerHistory.Full.Skip(start).OfType<PowerHistoryChangeEntity>()
                    .Any(change => change.Entity.Id == shifted.Id), "Box reshifts through its enchantment");
                ValidTreasure(shifted, "DALA_701");
            }
            SetDeck(game.Player1);
            H.Play(game, "DALA_708");
            H.Eq(5, game.Player1.DeckZone.Count, "Untold Splendor produces all five treasures");
            foreach (var card in game.Player1.DeckZone) ValidTreasure(card, "DALA_708");
        }
    }

    private static void ValidTreasure(IPlayable card, string source) =>
        H.Check(card.Card.Implemented && card.Card.Id.StartsWith("DALA_7", StringComparison.Ordinal)
            && card.Card.Id != source && card.Card.Id is not ("DALA_718" or "DALA_719"),
            source + " produced " + card.Card.Id);

    [CardTest("DALA_720", "DALA_721", "DALA_833t")]
    private static void AdventureCardsStayOutOfMatchGeneration()
    {
        foreach (var (name, format, drafted) in new[]
        {
            ("Standard", GenerationFormat.Standard, false),
            ("Wild", GenerationFormat.Wild, false),
            ("Arena", GenerationFormat.Standard, true)
        })
        {
            var game = H.NewGame(poolFormat: format, draftedDecks: drafted);
            foreach (var destination in Enum.GetValues<PoolDestination>())
            {
                NoAdventureCards(MatchRandomPool.For(game, destination).All, name + " random " + destination);
                NoAdventureCards(OfflineCardPools.Candidates(game, game.Player1.HeroClass,
                    new OfflinePoolFilter(scope: format == GenerationFormat.Wild ? PoolScope.Wild : PoolScope.Standard),
                    sourceDbfId: 0, destination: destination), name + " Discover " + destination);
            }
        }
        NoAdventureCards(Cards.AllStandard, "frozen Standard");
        NoAdventureCards(Cards.AllWild, "frozen Wild");
    }

    private static void NoAdventureCards(System.Collections.Generic.IReadOnlyList<Card> pool, string name)
    {
        H.Check(pool.Count > 0, name + " pool is populated");
        var leaked = pool.FirstOrDefault(card => card.Id.StartsWith("DALA_", StringComparison.Ordinal));
        H.Check(leaked == null, name + " leaked " + leaked?.Id);
    }

    [CardTest("DALA_721", "TIME_038")]
    private static void RunSlotSurvivesMovesAndRewindButGameplayCopiesHaveNoSlot()
    {
        var game = H.NewGame(seed: 1);
        var owner = game.Player1;
        var original = H.Top(owner, Yeti);
        int id = original.Id;
        const int slot = 17;
        RunDeckRules.InitializeSlots(owner, new[] { (original, slot) });
        Generic.Draw(owner, original);
        H.Check(original.Zone == owner.HandZone, "the physical card moves from deck to hand");
        H.Eq(slot, RunDeckRules.Slot(owner, original), "slot survives draw");
        H.Play(game, original);
        H.Check(original.Zone == owner.BoardZone, "the physical card moves from hand to board");
        H.Eq(slot, RunDeckRules.Slot(owner, original), "slot survives play");

        var handCopy = Generic.Copy(owner, original, original, Zone.HAND);
        H.Check(handCopy.Id != id && handCopy.Zone == owner.HandZone, "Actions.Copy creates a hand copy");
        var summonCopy = new SummonCopyTask(EntityType.TARGET);
        summonCopy.Process(game, owner, owner.Hero, original);
        var boardCopy = owner.BoardZone.Single(m => m.Id != id);
        var preserved = Generic.Copy(owner, original, original, Zone.PLAY, preserveBoardMinionState: true);
        var captured = Generic.Copy(owner, original, original, Zone.SETASIDE, preserveCapturedState: true);
        H.Check(preserved.Zone == owner.BoardZone && captured.Zone == owner.SetasideZone, "stateful copy destinations");
        var copies = new[] { handCopy, boardCopy, preserved, captured };
        foreach (var copy in copies)
        {
            H.Eq(Yeti, copy.Card.Id, "copy has the original card identity");
            H.Eq(0, RunDeckRules.Slot(owner, copy), "gameplay copy has no physical slot");
            H.Check(!copy.NativeTags.Keys.Any(RunDeckRules.IsInternalTag),
                "copy carries neither run-slot tag");
        }

        owner.UsedMana = 0;
        H.Play(game, "TIME_038");
        var rewind = game.Rewind;
        H.Check(rewind != null, "Rewind is offered");
        H.Check(game.TryAnswer(new DecisionAnswer(rewind.OfferChoiceId, rewind.ControllerId, new[] { rewind.RewindEntityId }),
            out string error), "Rewind is accepted: " + error);
        owner = game.Player1;
        H.Eq(slot, RunDeckRules.Slot(owner, game.IdEntityDic[id]), "rewound original retains its slot");
        H.Eq(Zone.PLAY, game.IdEntityDic[id].Zone.Type, "rewound original retains its board position");
        foreach (var copy in copies)
            H.Eq(0, RunDeckRules.Slot(owner, game.IdEntityDic[copy.Id]), "rewound copies remain unslotted");
    }

    [CardTest("DALA_721", "DALA_701")]
    private static void DuplatransmogrifierUsesOriginalSlotTypesAfterSnapshot()
    {
        var game = H.NewGame();
        var owner = game.Player1;
        var box = H.Give(owner, "DALA_701");
        var yeti = H.Top(owner, Yeti);
        RunDeckRules.InitializeSlots(owner, new[] { (box, 1), (yeti, 2) });
        var shiftedBox = Generic.ChangeEntityBlock(owner, box, H.Card(Raptor), true);
        var shiftedYeti = Generic.ChangeEntityBlock(owner, yeti, H.Card(Fireball), true);
        H.Check(shiftedBox is Minion && shiftedYeti is Spell, "fixture shifts both slot types");
        var deck = PowerHistoryBuilder.FullEntity(shiftedYeti).Entity.Tags;
        H.Check(!deck.Keys.Any(RunDeckRules.IsInternalTag), "original identity stays private");

        game = Game.LoadSnapshot(game.SaveSnapshot());
        owner = game.Player1;
        H.Play(game, "DALA_721", H.Summon(owner, Wisp));
        var edits = RunDeckRules.EditsOf(owner);
        var removed = edits.Single(e => e.Kind == RunDeckRules.EditKind.RemoveCard);
        H.Eq(2, removed.Slot, "only the original minion slot is retired");
        H.Eq(Yeti, removed.Card.Id, "journal names the original definition");
        H.Eq(Wisp, edits.Single(e => e.Kind == RunDeckRules.EditKind.AddCard).Card.Id, "replacement uses the chosen minion");
        H.Eq(1, RunDeckRules.Slot(owner, game.IdEntityDic[shiftedBox.Id]), "the transformed spell slot survives");
    }

    [CardTest("DALA_721")]
    private static void DuplatransmogrifierReplacesTheChosenTransformedSlot()
    {
        var game = H.NewGame();
        var owner = game.Player1;
        var chosen = H.Give(owner, Yeti);
        var other = H.Top(owner, Wisp);
        RunDeckRules.InitializeSlots(owner, new[] { (chosen, 1), (other, 2) });
        H.Play(game, chosen);
        Generic.ChangeEntityBlock(owner, chosen, H.Card(Raptor), true);
        AdventureTavernRules.ApplyUpgrade(owner, chosen, chosen, H.Card("DALA_913e"), fromSetup: true);
        H.Play(game, "DALA_721", (Minion)chosen);

        var edits = RunDeckRules.EditsOf(owner);
        H.Check(edits.Where(e => e.Kind == RunDeckRules.EditKind.RemoveCard).Select(e => e.Slot).SequenceEqual(new[] { 1, 2 }),
            "both original minion slots are retired");
        var replacements = edits.Where(e => e.Kind == RunDeckRules.EditKind.AddCard).ToArray();
        H.Check(replacements.Length == 2 && replacements.All(e => e.Card.Id == Raptor
            && edits.Any(upgrade => upgrade.Slot == e.Slot && upgrade.Kind == RunDeckRules.EditKind.AddEnchantment
                && upgrade.Card.Id == "DALA_913e")), "each replacement keeps the chosen form and its run upgrade");
    }

    [CardTest("DALA_721")]
    private static void DuplatransmogrifierKeepsBouncedMinionFromAnOriginalSpellSlot()
    {
        var game = H.NewGame();
        var owner = game.Player1;
        var spell = H.Give(owner, Fireball);
        var originalMinion = H.Top(owner, Yeti);
        RunDeckRules.InitializeSlots(owner, new[] { (spell, 1), (originalMinion, 2) });
        var transformed = (Minion)Generic.ChangeEntityBlock(owner, spell, H.Card(Raptor), true);
        H.Play(game, transformed);
        H.Check(Generic.ReturnToHandBlock(owner, transformed), "the transformed spell bounces to hand");

        H.Play(game, "DALA_721", H.Summon(owner, Wisp));
        var retired = RunDeckRules.EditsOf(owner).Where(e => e.Kind == RunDeckRules.EditKind.RemoveCard).ToArray();
        H.Check(retired.SequenceEqual(new[] { (RunDeckRules.EditKind.RemoveCard, 2, originalMinion.Card) }),
            "settlement retires only the original minion slot");
        H.Eq(1, RunDeckRules.Slot(owner, transformed), "the original spell slot stays bound");
    }

    [CardTest("DALA_721", "TIME_038")]
    private static void ResetSnapshotKeepsRunSlotAndQuestTimerPrivate()
    {
        var game = H.NewGame();
        var owner = game.Player1;
        var spell = H.Give(owner, Fireball);
        RunDeckRules.InitializeSlots(owner, new[] { (spell, 17) });
        var transformed = Generic.ChangeEntityBlock(owner, spell, H.Card(Raptor), true);
        const GameTag questTurns = (GameTag)34706;
        transformed.NativeTags[questTurns] = 2;
        H.Eq(3, transformed.NativeTags.Keys.Count(RunDeckRules.IsInternalTag), "all three slot tags are set");

        var tags = PowerHistoryBuilder.FullEntity(transformed, reset: true).Entity.Tags;
        H.Check(!tags.Keys.Any(RunDeckRules.IsInternalTag) && !tags.ContainsKey(questTurns),
            "reset overlays keep the run slot, original definition, and quest timer private");
        H.Eq(17, RunDeckRules.Slot(owner, transformed), "the engine still has the run slot");
        H.Eq(2, transformed[questTurns], "the engine still has the quest timer");
    }

    [CardTest("DALA_BOSS_05p", "DALA_BOSS_09p", "DALA_BOSS_09px", "DALA_BOSS_54p", "DALA_BOSS_68px")]
    private static void HistoryDependentPowersEnrollTheirFacts()
    {
        foreach (string id in new[] { "DALA_BOSS_05p", "DALA_BOSS_09p", "DALA_BOSS_09px", "DALA_BOSS_54p", "DALA_BOSS_68px" })
        {
            var game = H.NewGame(history: false);
            H.Check(H.Card(id).ConsumesHistory, id + " declares history consumption");
            Power(game, game.Player1, id);
            H.Check(game.HistoryFacts.CanonicalText().Split('\n').Contains("consumer:" + id),
                id + " enrolls history for canonical replay");
        }
    }
}
