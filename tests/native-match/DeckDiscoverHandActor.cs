using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineShowEntity = SabberStoneCore.Kettle.PowerHistoryShowEntity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    // Reproduces a playtest bug from 2026-10-24: after Xavius (and Tracking) the chosen card showed as an empty slot in
    // the hand and could not be played. Discover-from-deck used to offer the real deck cards; the client loads a hand
    // actor for every offered card, so the later draw reused that actor and then destroyed it. Offers are now
    // chooser-private SETASIDE proxies linked to the hidden deck originals, and the answer maps back to the
    // original, which is drawn normally. Opponent view: only nameless proxy ids may appear, never deck ids.
    private static void DeckDiscoverHandActor()
    {
        LegacyTrackingOffers();
        var failures = new List<string>();
        foreach (string cardId in new[] { "EDR_856", "CORE_DS1_184", "DS1_184", "JAIL_734", "TLC_515", "TIME_701" })
        foreach (bool opponent in new[] { false, true })
        foreach (bool fullHand in cardId == "EDR_856" ? new[] { false, true } : new[] { false })
        {
            string label = cardId + (opponent ? " opponent" : " owner") + (fullHand ? " full-hand" : "");
            void Expect(bool ok, string message) { if (!ok) failures.Add(label + ": " + message); }
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, Cards.HeroCard(CardClass.ROGUE),
                Enumerable.Repeat(Cards.FromId("CS2_182"), 30), 1337);
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            if (opponent)
            {
                InvokeProcess(match, EndTurnTask.Any(match.Game.Player1));
                FlushFieldHistory(match);
            }
            var game = match.Game; var owner = game.CurrentPlayer;
            owner.BaseMana = 10; owner.UsedMana = 0;
            foreach (var old in owner.HandZone.Concat(owner.DeckZone).ToArray())
                owner.SetasideZone.Add(old.Zone.Remove(old));
            var deck = new[] { "EDR_852", "CS2_182", "CS2_200" }
                .Select(id => EngineEntity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone)).ToArray();
            var source = Generic.DrawCard(owner, Cards.FromId(cardId));
            FlushFieldHistory(match);
            int start = capture.Packets.Count;
            if (!opponent)
            {
                typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
                var options = capture.Last<AllOptions>(14);
                int play = options.Options.FindIndex(o => o.MainOption?.Id == source.Id);
                Check(play >= 0, label + " native play option");
                match.SendOption(options.Id, play, 0, -1, source is SabberStoneCore.Model.Entities.Minion ? 1 : 0);
            }
            else
            {
                InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id));
                FlushFieldHistory(match);
            }
            var offers = owner.Choice.Choices.ToArray();
            Check(offers.Length == 3, label + " three offers");
            // Sweet Dreams deliberately returns its pick to DECK; select an ordinary hand delivery.
            int selected = offers.First(id => cardId != "EDR_856"
                || game.IdEntityDic[game.IdEntityDic[id][GameTag.DARK_GIFT_ENTITY]].Card.Id != "EDR_100t8");
            var chosen = deck.Single(c => c.Card.Id == game.IdEntityDic[selected].Card.Id);
            int offeredGift = chosen[GameTag.DARK_GIFT_ENTITY];
            var before = DeckDiscoverWireState(DeckDiscoverWireHistory(capture, 0));
            EntityChoices choice = null;
            if (!opponent)
            {
                choice = capture.Last<EntityChoices>(17);
                Check(choice.Entities.Count == offers.Length && choice.ChoiceType == 2 && choice.CountMin == 1 && choice.CountMax == 1,
                    label + " mandatory native GENERAL prompt");
                Expect(choice.Entities.Select((id, i) => before.TryGetValue(id, out var state) && state.Card == game.IdEntityDic[offers[i]].Card.Id).All(ok => ok),
                    "every choice actor must have its named identity before the choice packet");
            }
            if (fullHand)
            {
                while (owner.HandZone.Count < 10) Generic.DrawCard(owner, Cards.FromId("CS2_182"));
                FlushFieldHistory(match);
            }
            if (!opponent && cardId == "EDR_856")
            {
                var pending = DeckDiscoverWireState(DeckDiscoverWireHistory(capture, 0));
                Expect(offers.All(id => pending[game.IdEntityDic[id][GameTag.DARK_GIFT_ENTITY]].Card
                    == game.IdEntityDic[game.IdEntityDic[id][GameTag.DARK_GIFT_ENTITY]].Card.Id),
                    "gift identities stay visible throughout the pending choice");
            }
            int answerStart = capture.Packets.Count;
            if (!opponent) match.SendChoices(choice.Id, new List<int> { choice.Entities[Array.IndexOf(offers, selected)] });
            else
            {
                // The NPC answers through the bot's own task path (NativeMatch.Process -> AnswerDecision).
                InvokeProcess(match, ChooseTask.Pick(owner, selected));
                FlushFieldHistory(match);
            }
            Check(fullHand ? chosen.Zone == owner.GraveyardZone && owner.HandZone.Count == 10
                : owner.HandZone.Contains(chosen) && owner.LastCardDrawn == chosen.Id, label + " draws/burns original deck entity");
            Check(deck.Where(c => c != chosen).All(c => c.Zone == owner.DeckZone), label + " unchosen originals remain in DECK");
            var answer = DeckDiscoverWireHistory(capture, answerStart);
            var all = DeckDiscoverWireHistory(capture, 0);
            var after = DeckDiscoverWireState(all);
            var destination = fullHand ? EngineZone.GRAVEYARD : EngineZone.HAND;
            int hand = answer.FindIndex(e => IsZone(e, chosen.Id, destination)
                || fullHand && e.HasShowEntity && e.ShowEntity.Entity == chosen.Id && SnapshotTag(e, GameTag.ZONE) == (int)destination);
            Check(hand >= 0, label + " native " + destination + " transition");
            if (!opponent || fullHand)
            {
                Expect(answer.Take(hand + 1).Any(e => (e.HasFullEntity || e.HasShowEntity) && SnapshotEntity(e) == chosen.Id
                    && SnapshotName(e) == chosen.Card.Id && (fullHand || SnapshotTag(e, GameTag.ZONE) == (int)destination)),
                    "chosen original needs named reveal before/as it enters " + destination);
                Expect(after[chosen.Id] == (chosen.Card.Id, (int)destination), "chosen entity must end named in " + destination);
            }
            else
            {
                // Retail shows the opponent's choice as card backs: ids of nameless SETASIDE actors only, never deck ids.
                var opposing = capture.Packets.Skip(start).Where(p => p.Id == 17).Select(p => (EntityChoices)p.Message).ToList();
                Expect(opposing.Count == 1 && opposing[0].PlayerId == owner.PlayerId && opposing[0].Entities.Count == offers.Length,
                    "opponent choice is shown once, as the chooser's backs");
                Expect(opposing.SelectMany(c => c.Entities).All(id => !deck.Any(c => c.Id == id) && after.TryGetValue(id, out var shown) && shown.Card == ""),
                    "opposing choice actors are nameless and never real deck entities");
                Expect(capture.Packets.Skip(start).Any(p => p.Id == 13 && ((EntitiesChosen)p.Message).PlayerId == owner.PlayerId
                    && ((EntitiesChosen)p.Message).ChooseEntities.Id == opposing[0].Id), "opponent choice is concealed by EntitiesChosen");
                Expect(all.Where(e => deck.Any(c => c.Id == SnapshotEntity(e))).All(e => string.IsNullOrEmpty(SnapshotName(e))),
                    "opponent never sees original deck/hand identities");
                Expect(all.Where(e => offers.Contains(SnapshotEntity(e))).All(e => string.IsNullOrEmpty(SnapshotName(e))),
                    "opponent never sees offered identities");
                Expect(after[chosen.Id] == ("", (int)EngineZone.HAND), "opponent sees chosen card hidden in HAND");
            }
            if (!opponent)
            {
                Expect(choice.Entities.All(id => before[id].Zone == (int)EngineZone.SETASIDE && !deck.Any(c => c.Id == id)),
                    "native choice uses separate SETASIDE actors, never real deck IDs");
                int chosenProxy = choice.Entities[Array.IndexOf(offers, selected)];
                Expect(choice.Entities.All(id => !owner.HandZone.Any(c => c.Id == id) && after[id].Zone == (id == chosenProxy
                    ? (int)EngineZone.REMOVEDFROMGAME : (int)EngineZone.SETASIDE)),
                    "offer proxies never enter HAND/PLAY; the chosen proxy is retired so its big card cannot linger");
                Expect(answer.Count(e => IsZone(e, chosenProxy, EngineZone.REMOVEDFROMGAME)) == 1
                    && answer.FindIndex(e => IsZone(e, chosenProxy, EngineZone.REMOVEDFROMGAME)) > hand,
                    "chosen proxy retires once, after the original's " + destination + " transition");
                var offeredHistory = DeckDiscoverWireHistory(capture, start).TakeWhile(e => !IsZone(e, chosen.Id, destination)).ToList();
                for (int i = 0; i < offers.Length; i++)
                {
                    int id = choice.Entities[i];
                    if (deck.Any(c => c.Id == offers[i]))
                        Expect(offeredHistory.Any(e => e.HasFullEntity && SnapshotEntity(e) == id
                            && SnapshotTag(e, GameTag.LINKED_ENTITY) == offers[i]
                            && SnapshotTag(e, GameTag.CREATOR) == choice.Source), "proxy links original and creator");
                    if (cardId == "EDR_856")
                        Expect(offeredHistory.Any(e => e.HasFullEntity && SnapshotEntity(e) == id
                            && SnapshotTag(e, GameTag.DARK_GIFT_ENTITY) == game.IdEntityDic[offers[i]][GameTag.DARK_GIFT_ENTITY]),
                            "proxy displays original's Dark Gift");
                }
                Expect(capture.Last<EntitiesChosen>(13).ChooseEntities.Entities.Single() == choice.Entities[Array.IndexOf(offers, selected)],
                    "native answer acknowledges proxy ID");
            }
            Expect(all.Where(e => deck.Any(c => c.Id == SnapshotEntity(e) && (!fullHand || c != chosen)) && SnapshotTag(e, GameTag.ZONE) == (int)EngineZone.DECK)
                .All(e => string.IsNullOrEmpty(SnapshotName(e))), "originals never named in DECK on either connection");
            foreach (var rejected in deck.Where(c => c != chosen))
                Expect(after[rejected.Id] == ("", (int)EngineZone.DECK),
                    "unchosen entity " + rejected.Id + " must end hidden in DECK");
            if (cardId == "EDR_856")
            {
                var gift = game.IdEntityDic.Values.OfType<SabberStoneCore.Model.Entities.Enchantment>()
                    .Single(e => e.Target == chosen && e.Creator?.Id == offeredGift);
                Expect(answer.Any(e => (e.HasFullEntity || e.HasShowEntity) && SnapshotEntity(e) == gift.Id
                    && (opponent || fullHand ? SnapshotName(e) == "" : SnapshotName(e) == gift.Card.Id
                        && SnapshotTag(e, GameTag.ATTACHED) == chosen.Id)), "gift attachment identity/target obeys owner privacy");
            }
            DumpDrawHistory(label.Replace(' ', '-'), capture, start);
            DumpDeckDiscoverPackets(label.Replace(' ', '-'), capture, start);
            capture.SerializeAll();
            Console.WriteLine($"CHECK {label}: source={source.Id} offers={string.Join(",", offers)} chosen={chosen.Id}; hand reveal/privacy checked");
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static List<PowerHistoryData> DeckDiscoverWireHistory(Capture capture, int cursor)
    {
        var result = new List<PowerHistoryData>();
        foreach (var packet in capture.Packets.Skip(cursor).Where(p => p.Id == 19))
        {
            using var stream = new MemoryStream(); packet.Message.Serialize(stream); stream.Position = 0;
            var wire = new PowerHistory(); wire.Deserialize(stream); result.AddRange(wire.List);
        }
        return result;
    }

    private static void LegacyTrackingOffers()
    {
        var capture = new Capture();
        var encounter = new EncounterSpec {
            PlayerHero = "HERO_05", PlayerStartingHealth = 25,
            PlayerDeck = new[] { "NEW1_022", "EX1_536", "CS2_119", "DS1_185", "DS1_178",
                "EX1_531", "EX1_538", "EX1_539", "NEW1_031", "LOE_105", "EX1_544", "LOE_029" },
            PlayerHand = new[] { "DS1_184" },
            NpcHero = "LOOTA_BOSS_11h", NpcDeck = Enumerable.Repeat("EX1_392", 30).ToArray(),
            NpcStartingHealth = 20, MissionId = 2663, FirstPlayer = 1,
        };
        var match = new NativeMatch(capture.Send, "mage", "warrior", 4242) { Encounter = encounter };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        Check(ReferenceEquals(match.ActiveEncounter, encounter), "legacy Tracking uses the Dungeon Run encounter");
        var tracking = owner.HandZone.Single(card => card.Card.Id == "DS1_184");
        int deckBefore = owner.DeckZone.Count;
        var options = capture.Last<AllOptions>(14);
        int play = options.Options.FindIndex(option => option.MainOption?.Id == tracking.Id);
        Check(play >= 0, "Tracking is playable in Dungeon Run");
        match.SendOption(options.Id, play, 0, -1, 0);
        var choice = capture.Last<EntityChoices>(17);
        Check(choice.ChoiceType == 2 && choice.CountMin == 1 && choice.CountMax == 1 && choice.Entities.Count == 3,
            "modern Tracking in Dungeon Run offers three Discover choices from the deck");
        match.SendChoices(choice.Id, new List<int> { choice.Entities[1] });
        Check(owner.Choice == null && owner.DeckZone.Count == deckBefore - 1,
            "modern Tracking in Dungeon Run draws the chosen card and keeps the other deck cards");
        Console.WriteLine("PASS modern Tracking in Dungeon Run offers three Discover choices and keeps unchosen cards");

        MastersCallDeckChoice();
        VanTrackingChildRun();
        Console.WriteLine("PASS Master's Call deck draws and Classic VAN_DS1_184 (normal, short decks, full hand)");
    }

    private static (Capture Capture, NativeMatch Match, IPlayable[] Originals, int PlayStart)
        PlayDeckChoice(string label, string sourceCard, string[] deck)
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, Cards.HeroCard(CardClass.HUNTER),
            Enumerable.Repeat(Cards.FromId("CS2_182"), 30), 1337);
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game; var owner = game.Player1;
        Check(owner == game.CurrentPlayer, label + ": human starts");
        owner.BaseMana = 10; owner.UsedMana = 0;
        foreach (var old in owner.HandZone.Concat(owner.DeckZone).ToArray())
            owner.SetasideZone.Add(old.Zone.Remove(old));
        var originals = deck.Select(id => EngineEntity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone)).ToArray();
        var source = EngineEntity.FromCard(owner, Cards.FromId(sourceCard), zone: owner.HandZone);
        FlushFieldHistory(match);
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
        var options = capture.Last<AllOptions>(14);
        int play = options.Options.FindIndex(option => option.MainOption?.Id == source.Id);
        Check(play >= 0, label + ": native play option");
        int playStart = capture.Packets.Count;
        match.SendOption(options.Id, play, 0, -1, 0);
        return (capture, match, originals, playStart);
    }

    // Master's Call samples distinct definitions while the originals remain hidden in DECK. The
    // selected original is drawn. The old Classic Tracking contract would discard the other cards.
    private static void MastersCallDeckChoice()
    {
        const string label = "Master's Call";
        foreach (string pick in new[] { "CS2_182", "CS2_200" })
        {
            var (capture, match, deck, start) = PlayDeckChoice(label, "TRL_339", new[] { "CS2_182", "CS2_182", "CS2_200" });
            var owner = match.Game.Player1;
            var prompt = capture.Last<EntityChoices>(17);
            var initial = DeckDiscoverWireState(DeckDiscoverWireHistory(capture, 0));
            Check(prompt.ChoiceType == 2 && prompt.CountMin == 1 && prompt.CountMax == 1 &&
                prompt.Entities.Count == 2 && prompt.Entities.Select(id => initial[id].Card).Order().SequenceEqual(new[] { "CS2_182", "CS2_200" }),
                label + ": distinct named offers in the chooser's prompt");
            Check(prompt.Entities.All(id => initial[id].Zone == (int)EngineZone.SETASIDE && deck.All(card => card.Id != id)) &&
                deck.All(card => card.Zone == owner.DeckZone && initial[card.Id] == ("", (int)EngineZone.DECK)),
                label + ": original deck entities stay hidden and separate from the offers");
            int selected = prompt.Entities.Single(id => initial[id].Card == pick);
            int response = capture.Packets.Count;
            match.SendChoices(prompt.Id, new List<int> { selected });
            var drawn = owner.HandZone.Single();
            var after = DeckDiscoverWireState(DeckDiscoverWireHistory(capture, 0));
            var action = DeckDiscoverWireHistory(capture, response);
            Check(deck.Contains(drawn) && drawn.Card.Id == pick && owner.LastCardDrawn == drawn.Id &&
                after[drawn.Id] == (pick, (int)EngineZone.HAND), label + ": named original drawn exactly once");
            Check(owner.DeckZone.Count == 2 && deck.Where(card => card != drawn)
                .All(card => card.Zone == owner.DeckZone && after[card.Id] == ("", (int)EngineZone.DECK)),
                label + ": unchosen cards, including duplicates, stay hidden in DECK");
            Check(capture.Last<EntitiesChosen>(13).ChooseEntities.Entities.Single() == selected &&
                prompt.Entities.All(id => !action.Any(row => IsZone(row, id, EngineZone.HAND))) &&
                !DeckDiscoverWireHistory(capture, start).Any(row => deck.Any(c => c.Id == SnapshotEntity(row)) &&
                    SnapshotTag(row, GameTag.ZONE) == (int)EngineZone.DECK && !string.IsNullOrEmpty(SnapshotName(row))),
                label + ": acknowledge the offer without exposing a deck card or moving a display copy into hand");
            Check(!NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => packet.List))
                .Any(fault => fault.Rule == "R7"), label + ": native drop passes R7");
            capture.SerializeAll();
        }

        var (beasts, all, original, first) = PlayDeckChoice(label, "TRL_339", new[] { "CS2_120", "CS2_125", "EX1_531" });
        var hunter = all.Game.Player1;
        var final = DeckDiscoverWireState(DeckDiscoverWireHistory(beasts, 0));
        Check(hunter.Choice == null && hunter.DeckZone.Count == 0 && hunter.HandZone.Count == 3 &&
            !beasts.Packets.Skip(first).Any(p => p.Id == 17) && original.All(c => c.Zone == hunter.HandZone &&
                final[c.Id] == (c.Card.Id, (int)EngineZone.HAND)), label + ": draws all three Beasts without prompting");
        beasts.SerializeAll();
    }

    // Classic Tracking moves the originals into SETASIDE. The chooser sees named display actors,
    // the chosen original moves to hand, and the rejected originals remain outside the deck.
    private static void HandDeliveredSetasideScenario(string label, string sourceCard, string[] deck, bool fullHand)
    {
        var (capture, match, _, playStart) = PlayDeckChoice(label, sourceCard, deck);
        var game = match.Game;
        var owner = game.Player1;
        HandDeliveredChoiceWire(capture, match, owner, label,
            owner.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray(), pick: 0, fullHand, playStart);
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => packet.List));
        Check(faults.All(fault => fault.Rule != "R7"), label + ": human play passes R7");
    }

    // The wire contract shared by every hand-delivered SETASIDE choice. Mirrors DeckDiscoverHandActor's own
    // assertions: named proxies before the packet, LINKED_ENTITY/CREATOR links, the chosen original's own HAND (or
    // burn) transition, unchosen proxies that never enter HAND, and the chosen proxy retiring after the delivery.
    // playStart is the packet cursor from before the source was played.
    private static void HandDeliveredChoiceWire(Capture capture, NativeMatch match, Controller owner, string label,
        IPlayable[] offers, int pick, bool fullHand, int playStart)
    {
        var game = match.Game;
        var choice = capture.Last<EntityChoices>(17);
        Check(choice.ChoiceType == 2 && choice.CountMin == 1 && choice.CountMax == 1
            && choice.Entities.Count == offers.Length
            && owner.Choice.Choices.SequenceEqual(offers.Select(card => card.Id)),
            label + ": requires one of its " + offers.Length + " moved cards");
        var all = DeckDiscoverWireHistory(capture, 0);
        var before = DeckDiscoverWireState(all);
        Check(choice.Entities.All(id => before.TryGetValue(id, out var state)
            && state.Zone == (int)EngineZone.SETASIDE
            && offers.Any(card => card.Card.Id == before[id].Card)),
            label + ": names every client offer in SETASIDE before the choice packet");
        Check(choice.Entities.All(id => offers.All(card => card.Id != id))
            && offers.All(card => before[card.Id].Card == ""),
            label + ": only display actors carry card identities");
        var chosen = offers[pick];
        int chosenProxy = choice.Entities[pick];
        var destination = fullHand ? EngineZone.GRAVEYARD : EngineZone.HAND;
        if (fullHand)
        {
            while (owner.HandZone.Count < 10) Generic.DrawCard(owner, Cards.FromId("CS2_182"));
            FlushFieldHistory(match);
        }
        int answerStart = capture.Packets.Count;
        match.SendChoices(choice.Id, new List<int> { chosenProxy });
        var answer = DeckDiscoverWireHistory(capture, answerStart);
        var after = DeckDiscoverWireState(DeckDiscoverWireHistory(capture, 0));
        int hand = answer.FindIndex(e => IsZone(e, chosen.Id, destination)
            || fullHand && e.HasShowEntity && e.ShowEntity.Entity == chosen.Id && SnapshotTag(e, GameTag.ZONE) == (int)destination);
        Check(hand >= 0, label + ": native " + destination + " transition of the chosen original");
        Check(answer.Take(hand + 1).Any(e => (e.HasFullEntity || e.HasShowEntity) && SnapshotEntity(e) == chosen.Id
            && SnapshotName(e) == chosen.Card.Id),
            label + ": chosen original is named before/as it enters " + destination);
        Check((fullHand ? chosen.Zone == owner.GraveyardZone && owner.HandZone.Count == 10
                : owner.HandZone.Contains(chosen))
            && after[chosen.Id] == (chosen.Card.Id, (int)destination),
            label + ": delivers the original to " + destination);
        Check(choice.Entities.Where(id => id != chosenProxy).All(id => after[id].Zone == (int)EngineZone.SETASIDE
            && !owner.HandZone.Any(card => card.Id == id)),
            label + ": unchosen proxies stay in SETASIDE and never enter HAND");
        Check(offers.Where(card => card != chosen).All(card => card.Zone == owner.SetasideZone && after[card.Id].Card == ""),
            label + ": rejected originals stay out of the deck and remain hidden");
        Check(answer.Count(e => IsZone(e, chosenProxy, EngineZone.REMOVEDFROMGAME)) == 1
            && answer.FindIndex(e => IsZone(e, chosenProxy, EngineZone.REMOVEDFROMGAME)) > hand,
            label + ": chosen proxy retires once, after the original's " + destination + " transition");
        Check(capture.Last<EntitiesChosen>(13).ChooseEntities.Entities.Single() == chosenProxy,
            label + ": native answer acknowledges the proxy ID");
        var offeredHistory = DeckDiscoverWireHistory(capture, playStart)
            .TakeWhile(e => !IsZone(e, chosen.Id, destination)
                && !(fullHand && e.HasShowEntity && e.ShowEntity.Entity == chosen.Id && SnapshotTag(e, GameTag.ZONE) == (int)destination)).ToList();
        for (int i = 0; i < offers.Length; i++)
            Check(offeredHistory.Any(e => e.HasFullEntity && SnapshotEntity(e) == choice.Entities[i]
                && SnapshotTag(e, GameTag.LINKED_ENTITY) == offers[i].Id
                && SnapshotTag(e, GameTag.CREATOR) == choice.Source),
                label + ": proxy " + i + " carries LINKED_ENTITY and CREATOR");
        Console.WriteLine("CHECK " + label + ": named proxies, own-entity delivery, proxy retirement on the wire");
    }

    // The Classic printing VAN_DS1_184 runs the same legacy Tracking power. Its definitions need the installed
    // Classic catalog, so the scenario runs in a child process with a synthetic schema-2 catalog (the engine's card
    // registry is process-global and cannot be uninstalled).
    private static void VanTrackingChildRun()
    {
        var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath)
        { RedirectStandardOutput = true, RedirectStandardError = true };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("--van-tracking-only");
        using var child = System.Diagnostics.Process.Start(start);
        string output = child.StandardOutput.ReadToEnd(), error = child.StandardError.ReadToEnd();
        Check(child.WaitForExit(120000) && child.ExitCode == 0, "classic VAN Tracking child run:\n" + output + error);
    }

    private static void VanTrackingOffers()
    {
        var path = Path.GetTempFileName();
        try
        {
            var root = new XElement("ClassicCatalog", new XAttribute("schema", "2"));
            for (int i = 0; i < 503; i++)
            {
                bool hunterSpell = i < 2;
                string id = i == 0 ? "VAN_DS1_184" : i == 1 ? "VAN_EX1_611" : i == 502 ? "VAN_EX1_tk9" : $"VAN_fixture_{i}";
                root.Add(new XElement("Entity", new XAttribute("CardID", id), new XAttribute("ID", 990000 + i),
                    CatalogTag(GameTag.CARD_SET, 1646),
                    CatalogTag(GameTag.CARDTYPE, hunterSpell ? (int)CardType.SPELL : (int)CardType.MINION),
                    CatalogTag(GameTag.CLASS, hunterSpell ? (int)CardClass.HUNTER : (int)CardClass.NEUTRAL),
                    hunterSpell ? CatalogTag(GameTag.COST, i + 1) : CatalogTag(GameTag.ATK, 1),
                    hunterSpell ? null : CatalogTag(GameTag.HEALTH, 3),
                    i == 1 ? CatalogTag(GameTag.SECRET, 1) : null,
                    CatalogTag(GameTag.COLLECTIBLE, i < 382 ? 1 : 0)));
            }
            root.Save(path);
            SabberStoneCore.Loader.InstalledClassicDefinitions.InstallCache(path, (_, _) => true);
            ClassicCompatibility.Disable("synthetic catalog: classic profile features are not under test here");
            var printing = Cards.FromId("VAN_DS1_184");
            Check(printing.Implemented, "synthetic catalog binds VAN_DS1_184 to the base Tracking power");
            string[] pool = { "CS2_182", "CS2_200", "CS2_118" };
            HandDeliveredSetasideScenario("classic VAN Tracking", "VAN_DS1_184", pool, fullHand: false);
            HandDeliveredSetasideScenario("classic VAN Tracking one-card deck", "VAN_DS1_184", pool.Take(1).ToArray(), fullHand: false);
            HandDeliveredSetasideScenario("classic VAN Tracking two-card deck", "VAN_DS1_184", pool.Take(2).ToArray(), fullHand: false);
            HandDeliveredSetasideScenario("classic VAN Tracking full hand", "VAN_DS1_184", pool, fullHand: true);
            VanTrackingSecret();
            Console.WriteLine("PASS classic VAN_DS1_184 Tracking presents named choices through proxies (3, 2, 1 cards and full hand)");
        }
        finally { File.Delete(path); }
    }

    private static void VanTrackingSecret()
    {
        var (match, capture) = AnimationMatch(botTurn: true, deck: "player-core-hunter");
        var game = match.Game;
        var bot = game.Player2;
        var human = game.Player1;
        var attacker = (Minion)EngineEntity.FromCard(human, Cards.FromId("CS2_182"), zone: human.BoardZone);
        foreach (var card in bot.DeckZone.ToArray()) bot.SetasideZone.Add(bot.DeckZone.Remove(card));
        var bottom = EngineEntity.FromCard(bot, Cards.FromId("CS2_118"), zone: bot.DeckZone);
        var rejected = EngineEntity.FromCard(bot, Cards.FromId("CS2_200"), zone: bot.DeckZone);
        var trap = EngineEntity.FromCard(bot, Cards.FromId("VAN_EX1_611"), zone: bot.DeckZone);
        var top = EngineEntity.FromCard(bot, Cards.FromId("CS2_231"), zone: bot.DeckZone);
        var tracking = EngineEntity.FromCard(bot, Cards.FromId("VAN_DS1_184"), zone: bot.HandZone);
        FlushFieldHistory(match);

        void Act(PlayerTask task)
        {
            InvokeProcess(match, task);
            FlushFieldHistory(match);
        }

        int draws = bot.NumCardsDrawnThisTurn;
        Act(bot.Options().Single(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == tracking.Id));
        Check(bot.Choice.Choices.SequenceEqual(new[] { top.Id, trap.Id, rejected.Id }), "Classic Tracking offers the top three in order");
        InvokeProcess(match, ChooseTask.Pick(bot, trap.Id));
        Check(bot.HandZone.Contains(trap) && bot.NumCardsDrawnThisTurn == draws + 1 && bot.LastCardDrawn == trap.Id
            && bot.DeckZone.Single() == bottom && top.Zone == bot.SetasideZone && rejected.Zone == bot.SetasideZone,
            "Classic Tracking draws the original and removes the unpicked cards from the deck");
        Check(game.PowerHistory.Last.OfType<EngineShowEntity>().Any(row => row.Entity.Id == trap.Id
            && row.Entity.Tags[GameTag.ZONE] == (int)EngineZone.HAND), "Tracking's draw SHOW names the hand destination in engine history");
        FlushFieldHistory(match);
        Act(bot.Options().Single(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == trap.Id));
        Check(bot.SecretZone.Contains(trap) && trap.Cost == 2, "Freezing Trap entered SECRET with its original cost");
        Act(bot.Options().Single(t => t.PlayerTaskType == PlayerTaskType.END_TURN));

        // Independently exercise transport with an unmarked SETASIDE FULL/SHOW and subsequent opponent hand admission.
        var staged = EngineEntity.FromCard(bot, Cards.FromId("CS2_200"), zone: bot.SetasideZone);
        Generic.RemoveFromZone(bot, staged);
        Generic.AddHandPhase(bot, staged);
        FlushFieldHistory(match);
        int activation = capture.Packets.Count;
        var before = capture.HistorySnapshots(0, activation).SelectMany(packet => packet.List).ToArray();
        Check(!EmittedIds(before).Contains(trap.Card.Id), "no packet names Classic Freezing Trap before activation");
        foreach (var card in new[] { trap, staged })
        {
            var snapshots = before.Where(row => SnapshotEntity(row) == card.Id)
                .Select(row => row.HasFullEntity ? row.FullEntity : row.HasShowEntity ? row.ShowEntity : row.ChangeEntity).ToArray();
            Check(snapshots.Length > 0 && snapshots.All(snapshot => snapshot.Name.Length == 0),
                card.Card.Id + " stays anonymous in FULL, SHOW and CHANGE");
            Check(snapshots.All(snapshot => snapshot.Tags.All(tag => tag.Name != (int)GameTag.COST))
                && !before.Any(row => row.HasTagChange && row.TagChange.Entity == card.Id && row.TagChange.Tag == (int)GameTag.COST),
                card.Card.Id + " sends no private cost");
        }
        Check(before.Any(row => row.HasFullEntity && SnapshotEntity(row) == staged.Id)
            && before.Any(row => row.HasShowEntity && SnapshotEntity(row) == staged.Id
                && SnapshotTag(row, GameTag.ZONE) == (int)EngineZone.SETASIDE),
            "independent transport fixture sent both kinds of SETASIDE snapshots");

        Act(human.Options().Single(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
            && t.Source?.Id == attacker.Id && t.Target?.Id == bot.Hero.Id));
        var after = capture.HistorySnapshots(activation).SelectMany(packet => packet.List).ToList();
        int reveal = after.FindIndex(row => row.HasShowEntity && SnapshotEntity(row) == trap.Id && SnapshotName(row) == trap.Card.Id);
        int trigger = after.FindIndex(row => row.HasPowerStart && row.PowerStart.Source == trap.Id
            && (int)row.PowerStart.Type == (int)BlockType.TRIGGER);
        Check(!bot.SecretZone.Contains(trap) && human.HandZone.Contains(attacker) && reveal >= 0 && trigger > reveal,
            "Freezing Trap reveals for its real trigger and returns the attacker");
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => packet.List));
        Check(faults.All(fault => fault.Rule != "R7"), "Classic Tracking and Freezing Trap pass R7");
        Console.WriteLine("PASS #461 Classic Tracking draw and anonymous Freezing Trap until activation");
    }

    private static XElement CatalogTag(GameTag tag, int value) =>
        new XElement("Tag", new XAttribute("enumID", (int)tag), new XAttribute("value", value));

    private static Dictionary<int, (string Card, int Zone)> DeckDiscoverWireState(IEnumerable<PowerHistoryData> rows)
    {
        var state = new Dictionary<int, (string Card, int Zone)>();
        foreach (var row in rows)
        {
            int id = SnapshotEntity(row);
            if (id != 0)
            {
                var snapshot = row.HasFullEntity ? row.FullEntity : row.HasShowEntity ? row.ShowEntity : row.ChangeEntity;
                var zone = snapshot.Tags.LastOrDefault(t => t.Name == (int)GameTag.ZONE);
                state[id] = (snapshot.Name, zone?.Value ?? state.GetValueOrDefault(id).Zone);
            }
            if (row.HasHideEntity) state[row.HideEntity.Entity] = ("", row.HideEntity.Zone);
            if (row.HasTagChange && row.TagChange.Tag == (int)GameTag.ZONE)
                state[row.TagChange.Entity] = (state.GetValueOrDefault(row.TagChange.Entity).Card ?? "", row.TagChange.Value);
        }
        return state;
    }

    private static void DumpDeckDiscoverPackets(string label, Capture capture, int cursor)
    {
        string root = Environment.GetEnvironmentVariable("HS_DRAW_HISTORY_OUTPUT");
        if (string.IsNullOrEmpty(root)) return;
        string directory = Path.Combine(root, label);
        Directory.CreateDirectory(directory);
        var rows = new List<string>();
        foreach (var (packet, i) in capture.Packets.Skip(cursor).Select((packet, i) => (packet, i)))
        {
            using (var stream = File.Create(Path.Combine(directory, $"packet-{i}-{packet.Id}.bin"))) packet.Message.Serialize(stream);
            rows.Add($"{i}: packet={packet.Id} " + (packet.Message is EntityChoices choices
                ? $"CHOICES id={choices.Id} source={choices.Source} hideChosen={choices.HideChosen} entities={string.Join(",", choices.Entities)}"
                : packet.Message is EntitiesChosen chosen ? $"CHOSEN id={chosen.ChooseEntities.Id} entities={string.Join(",", chosen.ChooseEntities.Entities)}"
                : packet.Message.GetType().Name));
        }
        File.WriteAllLines(Path.Combine(directory, "packets.txt"), rows);
    }
}
