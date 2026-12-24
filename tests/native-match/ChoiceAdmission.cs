using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Text.Json;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

// This client-bound slice supplies the match ownership that comes from the live scene in the plugin.
internal static partial class ClientBridge
{
    internal static bool OwnsLiveMatch { get; set; }
}

internal static partial class Program
{
    private static AllOptions PublishOptions(NativeMatch match, Capture capture)
    {
        FlushFieldHistory(match);
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
        return capture.Last<AllOptions>(14);
    }

    private static List<PowerHistoryData> HistoryBefore(Capture capture, IProtoBuf input)
    {
        int end = capture.Packets.FindIndex(packet => ReferenceEquals(packet.Message, input));
        Check(end >= 0, "input packet missing from capture");
        return capture.HistorySnapshots(end: end).SelectMany(packet => packet.List).ToList();
    }

    private static int TagAtInput(IEnumerable<PowerHistoryData> rows, int id, GameTag key)
    {
        int value = 0;
        foreach (var row in rows)
        {
            if (SnapshotEntity(row) == id)
            {
                var snapshot = row.HasFullEntity ? row.FullEntity : row.HasShowEntity ? row.ShowEntity : row.ChangeEntity;
                var tag = snapshot.Tags.LastOrDefault(t => t.Name == (int)key);
                value = tag?.Value ?? (row.HasFullEntity ? 0 : value);
            }
            if (row.HasTagChange && row.TagChange.Entity == id && row.TagChange.Tag == (int)key)
                value = row.TagChange.Value;
        }
        return value;
    }

    private static void RecreatedBranchClearsParent()
    {
        const int branchId = 124, parentId = 123;
        var capture = new Capture();
        capture.Send(19, new PowerHistory { List = new() {
            new PowerHistoryData { FullEntity = new PowerHistoryEntity { Entity = branchId, Name = "ICC_832pa",
                Tags = new() { new PegasusGame.Tag { Name = (int)GameTag.PARENT_CARD, Value = parentId } } } }
        } });
        var originalInput = new AllOptions { Id = 1 };
        capture.Send(14, originalInput);
        Check(TagAtInput(HistoryBefore(capture, originalInput), branchId, GameTag.PARENT_CARD) == parentId,
            "original branch has its parent at input");

        capture.Send(19, new PowerHistory { List = new() {
            new PowerHistoryData { TagChange = new PowerHistoryTagChange {
                Entity = branchId, Tag = (int)GameTag.ZONE, Value = (int)EngineZone.REMOVEDFROMGAME } },
            new PowerHistoryData { FullEntity = new PowerHistoryEntity { Entity = branchId, Name = "ICC_832pa" } }
        } });
        var recreatedInput = new AllOptions { Id = 2 };
        capture.Send(14, recreatedInput);
        Check(TagAtInput(HistoryBefore(capture, recreatedInput), branchId, GameTag.PARENT_CARD) == 0,
            "recreated branch without PARENT_CARD has no parent at input");
    }

    // A valid engine pick has to refer to a created, named client actor before packet 17.
    // Deck Discover can present a different actor from the entity the engine will move.
    private static void AdmitGeneralChoice(NativeMatch match, Capture capture, EntityChoices choice)
    {
        if (choice.ChoiceType != (int)ChoiceType.GENERAL) return;
        var engine = match.Game.Player1.Choice;
        var offered = engine.Choices.Select(id => match.ValidateRecoveryChoice(choice.Id, new[] { id }).Single()).ToArray();
        Check(choice.CountMin == 1 && choice.CountMax == 1 && offered.SequenceEqual(choice.Entities)
            && offered.Distinct().Count() == offered.Length, "choice membership, cardinality and proxy mapping");
        var rows = HistoryBefore(capture, choice);
        var created = rows.Where(r => r.HasFullEntity).Select(r => r.FullEntity.Entity).ToHashSet();
        var state = DeckDiscoverWireState(rows);
        foreach (var (id, original) in offered.Zip(engine.Choices))
        {
            var offer = match.Game.IdEntityDic[original];
            var snapshot = DiscoverRealRules.ProjectOfferForNative(SabberStoneCore.Kettle.PowerHistoryBuilder.ShowEntity(offer).Entity);
            string expected = match.PresentationCardId(id, snapshot.Name, offer.Controller.PlayerId);
            state.TryGetValue(id, out var actor);
            Check(created.Contains(id) && actor.Card == expected && PinnedClientIds.Value.Contains(expected)
                && actor.Zone != (int)EngineZone.INVALID && actor.Zone != (int)EngineZone.REMOVEDFROMGAME,
                $"choice {choice.Id} from {engine.SourceId}: offer {id} ({offer.Card.Id}) expected {expected}, on wire {actor}");
        }
    }

    // Spectator services require the gameplay scene. This fixture is the friendly seat with no spectator.
    private static SpectatorManager NoSpectator() => null;
    private static IEnumerable<CodeInstruction> WithoutSpectatorService(IEnumerable<CodeInstruction> instructions)
        => Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(SpectatorManager), nameof(SpectatorManager.Get)),
            AccessTools.Method(typeof(Program), nameof(NoSpectator)));

    private static void CheckAssemblePicker(EntityChoices choice, List<PowerHistoryData> rows)
    {
        // Run the pinned selector on the actual component tags sent before packet 17.
        var state = (ChoiceCardMgr.ChoiceState)RuntimeHelpers.GetUninitializedObject(typeof(ChoiceCardMgr.ChoiceState));
        state.m_isFriendly = true;
        state.m_cards = new List<global::Card>();
        foreach (int id in choice.Entities)
        {
            var tags = new TagMap();
            tags.SetTag((int)AssembleRules.FirstHalf, TagAtInput(rows, id, AssembleRules.FirstHalf));
            tags.SetTag((int)AssembleRules.SecondHalf, TagAtInput(rows, id, AssembleRules.SecondHalf));
            var entity = RuntimeHelpers.GetUninitializedObject(typeof(global::Entity));
            AccessTools.Field(typeof(EntityBase), "m_tags").SetValue(entity, tags);
            var card = (global::Card)RuntimeHelpers.GetUninitializedObject(typeof(global::Card));
            AccessTools.FieldRefAccess<global::Card, global::Entity>(card, "m_entity") = (global::Entity)entity;
            state.m_cards.Add(card);
        }
        var game = AccessTools.Field(typeof(GameState), "s_instance");
        object previous = game.GetValue(null);
        var display = RuntimeHelpers.GetUninitializedObject(typeof(AlternateChoiceDisplayController));
        var select = AccessTools.Method(typeof(AlternateChoiceDisplayController), "ShouldUseAssembleDisplayOption",
            new[] { typeof(ChoiceCardMgr.ChoiceState), typeof(global::Entity) });
        // 37.2 also requires a tagged source and a complete four-card layout. Exercise both the
        // actual preview (no tagged source) and that positive control on the installed selector.
        bool requiresTarget = Enum.GetName(typeof(GAME_TAG), 4694) == "ASSEMBLE_TARGET";
        object source = null;
        if (requiresTarget)
        {
            source = RuntimeHelpers.GetUninitializedObject(typeof(global::Entity));
            var sourceTags = new TagMap();
            sourceTags.SetTag(4694, 1);
            AccessTools.Field(typeof(EntityBase), "m_tags").SetValue(source, sourceTags);
        }
        bool UsesAssemble() => (bool)select.Invoke(display, new[] { (object)state, source });
        var harmony = new Harmony("solostone.tests.assemble-picker");
        try
        {
            game.SetValue(null, RuntimeHelpers.GetUninitializedObject(typeof(GameState)));
            harmony.Patch(select, transpiler: new HarmonyMethod(typeof(Program), nameof(WithoutSpectatorService)));
            bool stock = UsesAssemble();
            Check(stock == !requiresTarget, "stock partial Assemble layout follows the client build");
            ClientBridge.InstallAssemblePicker(harmony);
            Check(UsesAssemble() == stock, "the plugin leaves non-local previews alone");
            ClientBridge.OwnsLiveMatch = true;
            Check(!UsesAssemble(), "local one/two-card preview routes into ordinary clickable picker");
            while (state.m_cards.Count < 4) state.m_cards.Add(state.m_cards[0]);
            Check(UsesAssemble(), "complete four-card layout still reaches Assemble");
            if (requiresTarget)
            {
                source = null;
                Check(!UsesAssemble(), "a complete layout without an Assemble target uses the ordinary picker");
            }
        }
        finally
        {
            ClientBridge.OwnsLiveMatch = false;
            harmony.UnpatchAll(harmony.Id);
            game.SetValue(null, previous);
        }
    }

    private static void AssembleAdmission()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText("data/runs/loot-v1.json"));
        var boss = catalog.RootElement.GetProperty("bosses").EnumerateArray().Single(row => row.GetProperty("id").GetString() == "the-darkness");
        var encounter = new EncounterSpec {
            PlayerHero = "HERO_08", PlayerDeck = MageRunDeck.Split(',').Append("BE_257").ToArray(), FirstPlayer = 1,
            NpcHero = boss.GetProperty("hero").GetString(),
            NpcDeck = boss.GetProperty("deck").EnumerateArray().SelectMany(row =>
                Enumerable.Repeat(row.GetProperty("id").GetString(), row.GetProperty("count").GetInt32())).ToArray(),
            PlayerHand = boss.GetProperty("playerHand").EnumerateArray().Select(row => row.GetString()).ToArray(),
            MissionId = catalog.RootElement.GetProperty("client").GetProperty("scenario").GetInt32()
        };
        foreach (var fixture in new (int Seed, string Body, string[] Donors, int Pick, int Halves)[] {
            (58, "CATA_458", new[] { "Mother Duck", "Curious Cumulus" }, 0, 1),
            (58, "CATA_458", new[] { "Mother Duck", "Curious Cumulus" }, 1, 2),
            (0, "CORE_EX1_559", new[] { "Primordial Drake", "Bronze Keeper" }, 0, 2) })
        {
            for (int half = 0; half < fixture.Halves; half++)
            {
                var capture = new Capture();
                var match = new NativeMatch(capture.Send, "mage", "mage", 1337) { Encounter = encounter };
                match.Start();
                match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
                var game = match.Game; var p = game.Player1;
                p.BaseMana = 10;
                var source = p.HandZone.SingleOrDefault(c => c.Card.Id == "BE_257") ?? Generic.Draw(p, p.DeckZone.Single(c => c.Card.Id == "BE_257"));
                game.SetRandomSeed(fixture.Seed);
                FlushFieldHistory(match);
                var choice = ChoiceRetirementPlay(match, capture, source, 0);
                AdmitGeneralChoice(match, capture, choice);
                Check(choice.HideChosen && choice.Entities.Select(i => game.IdEntityDic[i].Card.Name)
                    .SequenceEqual(fixture.Donors), "Thaw donor previews");
                int selected = choice.Entities[fixture.Pick], cursor = capture.Packets.Count;
                match.SendChoices(choice.Id, new List<int> { selected });
                var next = capture.Last<EntityChoices>(17);
                Check(next.Id != choice.Id && next.HideChosen && next.Entities.Count == fixture.Halves
                    && next.Entities.All(i => game.IdEntityDic[i].Card.Id == fixture.Body), "Thaw composite previews");
                int ackIndex = capture.Packets.FindIndex(cursor, packet => packet.Message is EntitiesChosen ack && ack.ChooseEntities.Id == choice.Id);
                Check(ackIndex >= cursor && ackIndex < capture.Packets.IndexOf((17, next)) && !History(capture, cursor).Any(r => IsZone(r, selected, EngineZone.REMOVEDFROMGAME)),
                    "Thaw acknowledges donor and keeps its actor alive during concealment");
                AdmitGeneralChoice(match, capture, next);
                int preview = next.Entities[half];
                var definition = game.IdEntityDic[preview].Card;
                var rows = HistoryBefore(capture, next);
                CheckAssemblePicker(next, rows);
                Check(definition[AssembleRules.FirstHalf] > 0 && definition[AssembleRules.SecondHalf] > 0
                    && TagAtInput(rows, preview, AssembleRules.FirstHalf) == definition[AssembleRules.FirstHalf]
                    && TagAtInput(rows, preview, AssembleRules.SecondHalf) == definition[AssembleRules.SecondHalf],
                    "Assemble preview publishes the selected component identities");
                match.SendChoices(next.Id, new List<int> { next.Entities[half] });
                Check(p.Choice == null && !game.Resolution.HasSuspendedEffect && p.HandZone.Any(c => c.Card.Id == fixture.Body
                    && c.Card[AssembleRules.FirstHalf] == definition[AssembleRules.FirstHalf]
                    && c.Card[AssembleRules.SecondHalf] == definition[AssembleRules.SecondHalf])
                    && capture.Last<AllOptions>(14).Id == match.HumanOptionsId, "Thaw completes and republishes options");
            }
        }
        for (int pick = 0; pick < 3; pick++)
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.DRUID);
            var p = match.Game.Player1;
            var scarab = Generic.DrawCard(p, Cards.FromId("LOE_029"));
            FlushFieldHistory(match);
            var choice = ChoiceRetirementPlay(match, capture, scarab, 1);
            AdmitGeneralChoice(match, capture, choice);
            Check(choice.Entities.Count == 3 && !choice.HideChosen, "Discover-to-hand keeps fly-to-hand actor");
            int id = choice.Entities[pick];
            match.SendChoices(choice.Id, new List<int> { id });
            Check(p.HandZone.Any(c => c.Id == id) && p.Choice == null && match.HumanOptionsId >= 0, "Discover click delivers card");
        }
    }

    private static void TransformedKun()
    {
        foreach (int branch in new[] { 0, 1 })
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.DRUID);
            var p = match.Game.Player1;
            var old = Generic.DrawCard(p, Cards.FromId("EX1_166"));
            FlushFieldHistory(match);
            var oldBranches = old.ChooseOnePlayables;
            var firstKun = Generic.ChangeEntityBlock(p, old, Cards.FromId("CFM_308"), true);
            var firstKunBranches = firstKun.ChooseOnePlayables;
            var vanilla = Generic.ChangeEntityBlock(p, firstKun, Cards.FromId("CS2_182"), true);
            Check(vanilla.ChooseOnePlayables == null, "transform to a card without Choose One clears the branch array");
            var kun = Generic.ChangeEntityBlock(p, vanilla, Cards.FromId("CFM_308"), true);
            var activeIds = kun.ChooseOnePlayables.Select(c => c.Id).ToArray();
            var clone = match.Game.CloneExact(history: false);
            var clonedKun = clone.IdEntityDic[kun.Id];
            Check(clonedKun.ChooseOnePlayables.SequenceEqual(activeIds.Select(id => clone.IdEntityDic[id])),
                "clone binds only the active Kun branches");
            var silentKun = Generic.ChangeEntityBlock(clone.Player1, clonedKun, kun.Card, true);
            var rebuiltKun = EngineEntity.FromCard(clone.Player1, kun.Card, id: kun.Id);
            Check(rebuiltKun.ChooseOnePlayables.SequenceEqual(silentKun.ChooseOnePlayables),
                "explicit-ID factory uses the current branches even when created without history links");
            var options = PublishOptions(match, capture);
            int index = options.Options.FindIndex(o => o.MainOption?.Id == kun.Id);
            var offered = options.Options[index].SubOptions.Select(s => s.Id);
            var rows = HistoryBefore(capture, options);
            Check(oldBranches.Concat(firstKunBranches).All(actor => actor[GameTag.PARENT_CARD] == kun.Id
                    && TagAtInput(rows, actor.Id, GameTag.PARENT_CARD) == 0)
                && activeIds.All(id => TagAtInput(rows, id, GameTag.PARENT_CARD) == kun.Id)
                && offered.SequenceEqual(activeIds)
                && kun.ChooseOnePlayables.All(c => c[GameTag.ENTITY_ID] == c.Id),
                "transformed Kun presents exactly its current branch actors");
            match.SendOption(options.Id, index, 0, branch, 1);
            Check(kun.Zone == p.BoardZone && (branch == 0 ? p.Hero.Armor == 10 : p.UsedMana == 0),
                "transformed Kun accepts the displayed branch");
        }
    }

    // Retail build-37.2 keeps every Morbid Swarm branch on the wire while at least one is playable,
    // with the unplayable branch carrying its PlayError; admission must reject that branch.
    private static void MorbidSwarmSubOptionErrors()
    {
        (NativeMatch match, Capture capture, Controller p, IPlayable card) Fixture()
        {
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "mage", "mage", 1337) {
                Encounter = new EncounterSpec { PlayerHero = "HERO_06", PlayerDeck = Enumerable.Repeat("CS2_182", 29).Append("EDR_813").ToArray(),
                    NpcHero = "LOOTA_BOSS_18h", NpcDeck = GiantRatDeck.Split(','), FirstPlayer = 1, MissionId = 2663 }
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var p = match.Game.Player1;
            p.BaseMana = 10; p.UsedMana = 0;
            var card = p.HandZone.FirstOrDefault(c => c.Card.Id == "EDR_813") ?? Generic.Draw(p, p.DeckZone.Single(c => c.Card.Id == "EDR_813"));
            return (match, capture, p, card);
        }

        // Under two Corpses: both branches advertised, damage carries REQ_MINIMUM_CORPSES=133 param 2.
        {
            var (match, capture, p, card) = Fixture();
            CorpseRules.Gain(p, 1);
            EngineEntity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
            var options = PublishOptions(match, capture);
            int index = options.Options.FindIndex(o => o.MainOption?.Id == card.Id);
            var subs = options.Options[index].SubOptions;
            Check(subs.Count == 2, "low corpses still advertise both sub-options");
            int ants = subs.FindIndex(s => match.Game.IdEntityDic[s.Id].Card.Id == "EDR_813a");
            int damage = subs.FindIndex(s => match.Game.IdEntityDic[s.Id].Card.Id == "EDR_813b");
            Check(ants == 0 && damage == 1, "Ants precedes the damage branch");
            Check(subs[ants].PlayError == 0 && subs[ants].PlayErrorParam == 0, "playable Ants carry no error");
            Check(subs[damage].PlayError == 133 && subs[damage].PlayErrorParam == 2, "unfunded damage carries REQ_MINIMUM_CORPSES 133/2");
            bool rejected = false;
            try { match.ValidateOption(options.Id, index, 0, damage, 0); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "ValidateOption rejects the disabled damage branch");
            Check(match.ValidateOption(options.Id, index, 0, ants, 0) != null, "ValidateOption accepts Ants");
        }
        // Funded damage with only an Elusive minion: damage carries REQ_TARGET_TO_PLAY=11 param 0.
        {
            var (match, capture, p, card) = Fixture();
            CorpseRules.Gain(p, 5);
            var elusive = (Minion)EngineEntity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
            elusive.CantBeTargetedBySpells = true;
            var options = PublishOptions(match, capture);
            int index = options.Options.FindIndex(o => o.MainOption?.Id == card.Id);
            var subs = options.Options[index].SubOptions;
            Check(subs.Count == 2, "Elusive board still advertises both sub-options");
            int ants = subs.FindIndex(s => match.Game.IdEntityDic[s.Id].Card.Id == "EDR_813a");
            int damage = subs.FindIndex(s => match.Game.IdEntityDic[s.Id].Card.Id == "EDR_813b");
            Check(subs[ants].PlayError == 0, "Elusive fallback keeps Ants clean");
            Check(subs[damage].PlayError == 11 && subs[damage].PlayErrorParam == 0, "Elusive-only board carries REQ_TARGET_TO_PLAY 11/0");
            bool rejected = false;
            try { match.ValidateOption(options.Id, index, 0, damage, 0); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "ValidateOption rejects the Elusive-gated damage branch");
        }
        // Funded damage with a full friendly board: Ants carries REQ_NUM_MINION_SLOTS=12 param 1, damage plays.
        {
            var (match, capture, p, card) = Fixture();
            for (int i = 0; i < 7; i++) EngineEntity.FromCard(p, Cards.FromId("CS2_182"), zone: p.BoardZone);
            var victim = (Minion)EngineEntity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
            CorpseRules.Gain(p, 5);
            var options = PublishOptions(match, capture);
            int index = options.Options.FindIndex(o => o.MainOption?.Id == card.Id);
            var subs = options.Options[index].SubOptions;
            Check(subs.Count == 2, "full board still advertises both sub-options");
            int ants = subs.FindIndex(s => match.Game.IdEntityDic[s.Id].Card.Id == "EDR_813a");
            int damage = subs.FindIndex(s => match.Game.IdEntityDic[s.Id].Card.Id == "EDR_813b");
            Check(subs[damage].PlayError == 0 && subs[damage].Targets.Single(t => t.Id == victim.Id).PlayError == 0, "funded damage stays clean with a legal target");
            Check(subs[ants].PlayError == 12 && subs[ants].PlayErrorParam == 1, "full board carries REQ_NUM_MINION_SLOTS 12/1");
            bool rejected = false;
            try { match.ValidateOption(options.Id, index, 0, ants, 0); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "ValidateOption rejects the full-board Ants branch");
            match.SendOption(options.Id, index, victim.Id, damage, 0);
            Check(victim.Damage == 4 && CorpseRules.Available(p) == 3, "chosen damage branch pays two Corpses for four");
        }
    }

    private static void ChoiceAdmission()
    {
        RecreatedBranchClearsParent();
        MorbidSwarmSubOptionErrors();
        AssembleAdmission();
        int cards = 0, clicks = 0;
        TransformedKun();
        var (bothCapture, bothMatch) = ChoiceRetirementMatch(CardClass.DRUID);
        var both = bothMatch.Game.Player1;
        both.ChooseBoth = true;
        var loti = Generic.DrawCard(both, Cards.FromId("TRL_343"));
        var bothOptions = PublishOptions(bothMatch, bothCapture);
        bothMatch.SendOption(bothOptions.Id, bothOptions.Options.FindIndex(o => o.MainOption?.Id == loti.Id), 0, -1, 1);
        Check(both.BoardZone.Any(m => m.Id == loti.Id && m.Card.Id == "TRL_343et1"), "Loti combined form");
        foreach (var card in Cards.All.Where(c => c.Implemented && c.ChooseOne)
            .OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            cards++;
            int branches = 1;
            for (int branch = 1; branch <= branches; branch++)
            {
                var capture = new Capture();
                var match = new NativeMatch(capture.Send, "mage", "mage", 1337) {
                    Encounter = new EncounterSpec { PlayerHero = "HERO_06", PlayerDeck = Enumerable.Repeat("CS2_182", 29).Append(card.Type == CardType.HERO_POWER ? "CS2_182" : card.Id).ToArray(),
                        NpcHero = "LOOTA_BOSS_18h", NpcDeck = GiantRatDeck.Split(','), FirstPlayer = 1, MissionId = 2663 }
                };
                match.Start();
                match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
                var p = match.Game.Player1;
                p.BaseMana = 10; p.UsedMana = 0;
                CorpseRules.Gain(p, 5);
                foreach (var side in new[] { p, p.Opponent })
                {
                    EngineEntity.FromCard(side, Cards.FromId("CS2_168"), zone: side.BoardZone);
                    ((Minion)EngineEntity.FromCard(side, Cards.FromId("CS2_182"), zone: side.BoardZone)).Damage = 1;
                }
                EngineEntity.FromCard(p.Opponent, Cards.FromId("JAIL_877"), zone: p.Opponent.BoardZone);
                IPlayable source;
                if (card.Type == CardType.HERO_POWER)
                {
                    new ReplaceHeroPower(card).Process(match.Game, p, p.Hero, null);
                    source = p.Hero.HeroPower;
                }
                else source = p.HandZone.FirstOrDefault(c => c.Card == card) ?? Generic.Draw(p, p.DeckZone.Single(c => c.Card == card));
                branches = source.ChooseOnePlayables.Length;
                var options = PublishOptions(match, capture);
                var legal = p.Options().Where(t => (t.Source ?? (t is HeroPowerTask ? p.Hero.HeroPower : null)) == source && t.ChooseOne == branch).ToArray();
                Check(legal.Length > 0, card.Id + " fixture needs a legal branch " + branch);
                var index = options.Options.FindIndex(o => o.MainOption?.Id == source.Id && o.MainOption.PowerKeyword == 0);
                var subs = options.Options[index].SubOptions;
                var actor = source.ChooseOnePlayables[branch - 1];
                int sub = subs.FindIndex(s => s.Id == actor.Id && s.PlayError == 0);
                Check(sub >= 0, card.Id + " missing branch " + branch);
                var rows = HistoryBefore(capture, options);
                Check(rows.Any(r => r.HasFullEntity && r.FullEntity.Entity == actor.Id), card.Id + " branch actor was never created");
                var state = DeckDiscoverWireState(rows);
                Check(state.TryGetValue(actor.Id, out var shown) && shown.Card == actor.Card.Id && PinnedClientIds.Value.Contains(shown.Card) && shown.Zone == (int)EngineZone.SETASIDE,
                    card.Id + " branch " + branch + " actor " + actor.Id + " " + shown);
                Check(TagAtInput(rows, actor.Id, GameTag.PARENT_CARD) == source.Id, card.Id + " branch actor attached at input");
                Check(subs[sub].Targets.All(t => t.PlayError == 0) && subs[sub].Targets.Select(t => t.Id).ToHashSet()
                    .SetEquals(legal.Where(t => t.ActionTarget != null).Select(t => t.ActionTarget.Id)), card.Id + " branch targets");
                foreach (var task in legal)
                    Check(match.ValidateOption(options.Id, index, task.ActionTarget?.Id ?? 0, sub, task is PlayCardTask placement ? placement.ZonePosition + 1 : 0).ChooseOne == branch,
                        card.Id + " resolves advertised click");
                var play = legal.First();
                int cursor = capture.Packets.Count;
                match.SendOption(options.Id, index, play.ActionTarget?.Id ?? 0, sub, play is PlayCardTask selectedPlay ? selectedPlay.ZonePosition + 1 : 0);
                clicks++;
                Check(source.Zone != p.HandZone, card.Id + " selected branch played");
                if (card.Id == "TRL_343")
                    Check(p.BoardZone.Any(m => m.Id == source.Id && m.Card.Id == actor.Card.Id[..^1] + "2"), "Loti branch form");
                if (card.Id == "ICC_832p")
                {
                    Check(p.Hero.Armor == (branch == 1 ? 3 : 0) && p.Hero.AttackDamage == (branch == 2 ? 3 : 0), "Malfurion power effect");
                    var starts = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List)
                        .Where(row => row.HasPowerStart && row.PowerStart.Source == source.Id).Select(row => row.PowerStart).ToArray();
                    Check(starts.Single(start => (int)start.Type == (int)BlockType.PLAY).SubOption == branch - 1,
                        "Malfurion PLAY selects chosen branch");
                    Check(starts.Single(start => (int)start.Type == (int)BlockType.POWER).SubOption == branch - 1,
                        "Malfurion POWER selects chosen branch");
                }
                if (card.Id == "ICC_832")
                    Check(p.BoardZone.Count(m => m.Card.Id == (branch == 1 ? "ICC_832t4" : "ICC_832t3")) == 2, "Malfurion summons");
                if (card.Id == "EDR_525")
                    Check(p.Hero.Weapon?.AppliedEnchantments.Any(e => e.Card.Id == (branch == 1 ? "EDR_525e1" : "EDR_525e")) == true, "Barbed Thorn enchantment");
                if (card.Id == "CFM_308")
                    Check(p.Hero.Armor == (branch == 1 ? 10 : 0) && p.UsedMana == (branch == 1 ? 10 : 0), "Kun branch outcome");
            }
        }
        Console.WriteLine($"PASS choice admission: {cards} Choose One cards, {clicks} branches, transformed Kun, Discover and chained Assemble");
    }
}
