using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using SoloStone.MatchLink;
using SoloStone.Server.Core;
using SoloStone.Server.Host;
using SoloStone.Practice;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.MatchLab;

internal static class UiCheck
{
    private static void CheckBoardQueue(string root)
    {
        var path = Path.Combine(root, "board");
        var binding = Guid.NewGuid();
        var match = Guid.NewGuid();
        var seat = 2;
        var first = new BoardFrameDto(binding.ToString("N"), match.ToString(), seat, 1, 0, false, [new(19, [4])]);
        using var link = new SeatLink(path);
        var channel = link.Board;
        channel.Enqueue(first, "wild_ranked");
        channel.Enqueue(first with { Sequence = 2, Packets = [] }, "wild_ranked");
        var display = SeatChannel.ReadBoard(path);
        if (display.Format != 1 || display.Stamp.Sequence != 1) throw new Exception("frame overwritten before ack");
        SeatChannel.Acknowledge(path, display.Stamp with { Seat = 1 });
        channel.PollBoard(null, false);
        if (SeatChannel.ReadBoard(path).Stamp.Sequence != 1) throw new Exception("other seat advanced frame");
        SeatChannel.Acknowledge(path, display.Stamp);
        channel.PollBoard(null, false);
        var second = SeatChannel.ReadBoard(path);
        if (second.Stamp.Sequence != 2) throw new Exception("missing ordered frame");
        SeatChannel.Acknowledge(path, second.Stamp);
        channel.PollBoard(null, false);
        if (File.Exists(Path.Combine(path, SeatChannel.BoardFile))) throw new Exception("unreleased frame");
        var gesture = new BoardGesture(second.Stamp, "choice", 2, 0, 0, -1, 0, [4, 5]);
        EntityViewDto hero = new(1, "id", "test", "hero", seat, 0, 30, 30, 0);
        SideDto side = new(seat, "player", hero, hero, null, 0, 30, 0, 0, 0, []);
        PlayerViewDto view = new(seat, "p", side, side with { Seat = 1 }, [], [], [], []);
        var state = new StateSnapshotDto(match.ToString(), 0, "mulligan", 0, 0, view, [], "", null, 0);
        SeatChannel.SubmitBoard(path, gesture with { Stamp = gesture.Stamp with { Binding = Guid.NewGuid() } });
        if (channel.PollBoard(state, true) != null) throw new Exception("other binding sent a move");
        SeatChannel.SubmitBoard(path, gesture);
        if (channel.PollBoard(state, true) is not { Kind: "choice", Picks: [4, 5] }) throw new Exception("lost board gesture");
        SeatChannel.SubmitBoard(path, gesture);
        if (channel.PollBoard(state, true) != null) throw new Exception("repeated board input");
        Console.WriteLine("PASS ordered local board frames, seat binding and single-use input");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetDefaultFont(new Font("Microsoft YaHei UI", 10f));
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        bool realWindow = args is ["--linked-window"];
        if (realWindow) SeatForm.RequirePrivateGame();
        var root = Directory.CreateTempSubdirectory("solo-ui-");
        DisplaySettings.Root = root.FullName;
        // There is no common duration for three independent UI games. Only a completed
        // transition earns more time. Per-step deadlines and the action bound still apply.
        using var stop = new CancellationTokenSource(realWindow ? TimeSpan.FromSeconds(630) : TimeSpan.FromMinutes(3));
        using var host = new GameServer(new(IPAddress.Loopback, 0, Path.Combine(root.FullName, "runtime")));
        var ep = host.Start();
        var server = Task.Run(() => host.RunAsync(stop.Token));
        try
        {
            CheckBoardQueue(root.FullName);
            // Automation uses disposable identities and a separate settings directory.
            using var a = new SeatForm(ep, false, true, device: new FriendIdentity(false, ECDsa.Create(ECCurve.NamedCurves.nistP256)));
            using var b = new SeatForm(ep, true, true, device: new FriendIdentity(true, ECDsa.Create(ECCurve.NamedCurves.nistP256)));
            string? capture = args is ["--capture", var directory] ? Directory.CreateDirectory(directory).FullName : null;
            Exception? failure = null;
            a.Invite += b.AcceptInvite;
            a.ModeSelected += b.UseMode;
            foreach (var form in new[] { a, b })
            {
                form.ShowInTaskbar = false;
                form.Opacity = 0;
                form.Size = new Size(1060, 1000);
            }
            a.Shown += async (_, _) =>
            {
                try
                {
                    if (realWindow) await SeatForm.CheckPrivateGame(a, b, root.FullName, stop.Token);
                    else await SeatForm.Drive(a, b, root.FullName, capture, stop);
                }
                catch (Exception error) { failure = error; }
                finally { b.Close(); a.Close(); }
            };
            b.Show();
            Application.Run(a);
            if (failure != null) throw failure;
            Console.WriteLine("MATCH_LAB_WINDOWS PASS");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            stop.Cancel();
            server.GetAwaiter().GetResult();
            root.Delete(true);
        }
    }
}

internal sealed partial class SeatForm
{
    protected override bool ShowWithoutActivation => true;
    internal static async Task Drive(SeatForm a, SeatForm b, string root, string? capture, CancellationTokenSource watchdog)
    {
        var token = watchdog.Token;
        var pair = new[] { a, b };
        void Capture(Control control, string name)
        {
            if (capture == null) return;
            using var bmp = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
            bmp.Save(Path.Combine(capture, name + ".png"));
        }
        async Task Until(Func<bool> done, string phase)
        {
            for (int i = 0; i < 650; i++)
            {
                await Task.Delay(12, token);
                if (done())
                {
                    watchdog.CancelAfter(TimeSpan.FromMinutes(3));
                    return;
                }
            }
            throw new TimeoutException(phase + " " + string.Join(" / ", pair.Select(p =>
                p.status.Text + " " + p.notice.Text + " " + p.client?.State?.Phase + " " + p.client?.State?.Version)));
        }
        var journal = new MatchJournal(Path.Combine(root, "runtime"));
        string gameFolder = Path.Combine(root, "local-game");
        using var link = new SeatLink(gameFolder);
        try { using var invalid = new SeatLink(gameFolder); throw new InvalidOperationException("multiple writers"); }
        catch (IOException) { }
        int linkedActions = 0;
        async Task SubmitLinked(SeatForm form, int index, int mask = 0)
        {
            var state = form.client!.State!;
            link.Poll(form.board, state, true);
            var visible = SeatChannel.ReadView(gameFolder);
            if (!visible.Proof.IsPlayerSafe() || visible.Seat != form.saved!.Seat ||
                visible.Version != state.Version || visible.Match != Guid.Parse(state.MatchId))
                throw new InvalidDataException("wrong game seat");
            SeatChannel.Submit(gameFolder, visible, index, mask);
            var move = link.Poll(form.board, state, true) ?? throw new InvalidDataException("game input lost");
            SeatChannel.Submit(gameFolder, visible, index, mask);
            if (link.Poll(form.board, state, true) != null) throw new InvalidDataException("reused game input");
            if (mask != 0 && !move.MulliganEntityIds.SequenceEqual(state.PlayerView!.MulliganOffer.Take(1)))
                throw new InvalidDataException("incorrect mulligan subset");
            linkedActions++;
            await form.Submit(ProtocolMessageTypes.Action, move);
        }
        foreach (string variant in new[] { "custom", "hero", "deck" })
        {
            bool draft = variant != "custom";
            bool heroDraft = variant == "hero";
            await Until(() => a.enter.Enabled && b.deck.Items.Count >= 2, "connect");
            if (!draft)
            {
                foreach (var side in pair)
                {
                    if (!side.build.Enabled) throw new InvalidOperationException("custom deck editor disabled");
                    using var workshop = new DeckWorkshop(side.editorCatalog, side.Mode!.Value,
                        side.client!.Hello.PlatformRules, side.custom) { Opacity = 0, ShowInTaskbar = false };
                    workshop.Show();
                    var result = workshop.BuildCustom(side.joining ? "HERO_01" : "HERO_08", Capture);
                    side.LoadLibrary(result.Id);
                    side.priorSelection = result.Id;
                    if ((side.deck.SelectedItem as DeckItem)?.Deck.Id != result.Id)
                        throw new InvalidOperationException("custom deck selection lost");
                }
            }
            Capture(a, "lobby");
            if (draft)
            {
                a.tabs.SelectedTab = a.settings;
                a.editor.EnableDraft(heroDraft);
                Capture(a, "rules");
                a.tabs.SelectedTab = a.lobby;
            }
            if (!draft)
            {
                await a.RegisterPlayer();
                await b.RegisterPlayer();
                await Until(() => a.self != null && b.self != null, "players online");
                await a.RequestPeople();
                await Until(() => a.players.Count == 1 && a.players[0].Id == b.self!.Id, "friend presence");
                a.tabs.SelectedTab = a.friends;
                a.favorite.PerformClick();
                if (!a.identity.Favorites.ContainsKey(b.self!.Id)) throw new InvalidDataException("friend not pinned");
                Capture(a, "friends");
                a.tabs.SelectedTab = a.lobby;
                await a.SendLobbyView(link);
                var view = SeatChannel.ReadLobby(gameFolder);
                var priorDeckId = ((DeckItem)a.deck.SelectedItem!).Deck.Id;
                var code = DeckCodes.Encode(a.Mode!.Value, ((DeckItem)a.deck.SelectedItem!).Deck);
                SeatChannel.SendLobby(gameFolder, view, LobbyIntent.UseDeck, -1, code);
                await a.SendLobbyView(link);
                if ((a.deck.SelectedItem as DeckItem)?.Deck.Id != "linked")
                    throw new InvalidDataException("in-game deck transfer rejected");
                a.deck.SelectedItem = a.deck.Items.Cast<DeckItem>().Single(d => d.Deck.Id == priorDeckId);
                await a.SendLobbyView(link);
                var selected = SeatChannel.ReadLobby(gameFolder);
                if (selected.Nonce == view.Nonce || SeatChannel.AcceptsLobby(selected,
                    new LobbyInput(view.Nonce, LobbyIntent.Invite, 0, ""))) throw new InvalidDataException("stale invitation");
                SeatChannel.SendLobby(gameFolder, selected, LobbyIntent.Invite, 0);
                await a.SendLobbyView(link);
                await Until(() => b.Receiving && b.acceptChallenge.Enabled && a.invitation != null, "incoming invitation");
                if (b.self.Id != b.invitation!.To.Id || b.invitation.From.Id != a.self!.Id)
                    throw new InvalidDataException("wrong friend");
                b.deck.SelectedItem = b.deck.Items.Cast<DeckItem>().Single(row => Guid.TryParse(row.Deck.Id, out _));
                Capture(b, "incoming");
                string second = Path.Combine(root, "second-game");
                using var guest = new SeatLink(second);
                await b.SendLobbyView(guest);
                var prompt = SeatChannel.ReadLobby(second);
                SeatChannel.SendLobby(second, prompt, LobbyIntent.Accept);
                await b.SendLobbyView(guest);
                Console.WriteLine("PASS friend list, F6 deck transfer, nonce binding, specific player challenge and acceptance");
            }
            else
            {
                a.enter.PerformClick();
                await Until(() => b.enter.Enabled, "invite");
                if (b.currentList?.Room?.Rules.NeedsDraft() != draft || b.build.Enabled == draft)
                    throw new InvalidOperationException("room rules missing in preview");
                b.enter.PerformClick();
            }
            if (draft)
            {
                for (int i = 0; i < 4; i++)
                {
                    await Until(() => pair.All(f => f.client?.Draft?.Revision == i && f.client?.Draft?.ActiveSeat != 0)
                        && pair.Any(p => p.move.Enabled), "ban-pick " + i);
                    var seat = pair.Single(p => p.move.Enabled);
                    if (heroDraft)
                    {
                        string heroId = new[] { "HERO_02", "HERO_03", "HERO_01", "HERO_08" }[i];
                        seat.choice.SelectedItem = seat.choice.Items.Cast<DraftChoice>().Single(p => p.Id == heroId);
                    }
                    Capture(seat, heroDraft ? "hero" : "draft");
                    seat.move.PerformClick();
                }
            }
            if (heroDraft)
            {
                await Until(() => pair.All(p => p.client?.Draft?.Phase == "building" && p.move.Enabled), "draft build");
                foreach (var side in pair)
                {
                    side.choice.SelectedItem = side.choice.Items.Cast<DeckItem>().Single(d => Guid.TryParse(d.Deck.Id, out _));
                    if (!side.buildAfterPick.Enabled) throw new InvalidOperationException("hero crafting unavailable");
                }
                a.move.PerformClick();
                await Until(() => b.client!.Draft!.LockedA && b.move.Enabled && !a.move.Enabled, "hero lock");
                if (b.choice.SelectedItem is not DeckItem choice || !Guid.TryParse(choice.Deck.Id, out _))
                    throw new InvalidOperationException("peer action reset my selection");
                Capture(b, "lock");
                b.move.PerformClick();
            }
            await Until(() => pair.All(p => p.client?.State?.Phase == "mulligan" && p.pending == null), "deal");
            Capture(a, "opening");
            if (!draft)
            {
                a.proofs.Opacity = 0;
                a.proofs.Toggle(a);
                a.proofs.CheckDisplay();
                Capture(a.proofs, "proof");
                a.proofs.Hide();
            }
            if (!draft)
            {
                await SubmitLinked(a, 0, 1);
                b.board.AutoPlay();
            }
            else foreach (var seat in pair) seat.board.AutoPlay();
            await Until(() => pair.All(p => p.client?.State?.Version == 1), "mulligan");
            if (!draft)
            {
                await b.client!.DisposeAsync();
                await Until(() => b.client is { Disconnected: false, State.Version: 1 } && a.client!.PeerOnline,
                    "resume");
            }
            int steps = 0;
            while (!a.ended && steps++ < 450)
            {
                var state = a.client!.State!;
                var seat = pair[state.ActiveSeat - 1];
                if (steps == 8) Capture(seat, "main");
                if (seat == a && !draft)
                {
                    var game = seat.board.Project(true);
                    var index = Array.IndexOf(game.Moves, PracticePilot.Choose(state));
                    await SubmitLinked(a, index);
                }
                else seat.board.AutoPlay();
                await Until(() => pair.All(p => p.client?.State?.Version > state.Version && p.pending == null), "play");
                if (a.client.State!.PublicHash != b.client!.State!.PublicHash) throw new InvalidDataException("diverged");
                if (steps % 40 == 0)
                    Console.WriteLine($"UI progress variant={variant} actions={steps} turn={state.Turn} phase={state.Phase}");
            }
            if (!a.ended || !b.ended) throw new InvalidOperationException($"unfinished {variant}, turn {a.client!.State!.Turn}");
            var id = Guid.Parse(a.saved!.MatchId);
            var replay = MatchJournal.Verify(journal.PathFor(id), new RulesetCatalog());
            if (!draft || heroDraft)
            {
                var header = JsonSerializer.Deserialize<MatchHeader>(File.ReadLines(journal.PathFor(id)).First(), ProtocolJson.Options)!;
                foreach (var side in pair)
                {
                    var picked = heroDraft ? side.custom.Read(side.Mode!.Ruleset, _ => { }).First(s => s.Complete).Deck
                        : ((DeckItem)side.deck.SelectedItem!).Deck;
                    var submitted = side.joining ? header.Second : header.First;
                    if (picked.HeroId != submitted.HeroId || !picked.Cards.SequenceEqual(submitted.DeckCardIds) ||
                        !Guid.TryParseExact(picked.Id, "N", out _)) throw new InvalidOperationException("wrong submitted deck");
                }
                Console.WriteLine("PASS custom decks reach both seats in saved order");
            }
            foreach (var seat in pair)
                ReceiptVerifier.Compare(replay, Path.Combine(root, "receipts", seat.seatName, id.ToString("N") + ".jsonl"));
            Console.WriteLine($"PASS UI variant={variant} steps={steps} receipts={replay.CompletedOpenings().Count} both verified");
            foreach (var seat in pair) seat.leave.PerformClick();
        }
        if (linkedActions < 4) throw new InvalidOperationException("missing linked actions");
        Console.WriteLine($"PASS shared in-game channel moves={linkedActions}, single-use and seat bound");
    }
}

internal sealed partial class DeckWorkshop
{
    protected override bool ShowWithoutActivation => true;
    internal PresetDto BuildCustom(string heroId, Action<Control, string> capture)
    {
        New(heroId);
        name.Text = "联机测试套牌";
        var list = available.Where(c => c.Card.MaxAllowedInDeck == 2 && c.Card.Cost is >= 1 and <= 4
            && c.Card.Type == SabberStoneCore.Enums.CardType.MINION
            && !SabberStoneCore.Actions.FabledRules.IsFabled(c.Card.Id)
            && !SabberStoneCore.Actions.DeckbuildingRules.HasSideboard(c.Card.Id)
            && c.Card[(SabberStoneCore.Enums.GameTag)997] == 0)
            .DistinctBy(c => c.Card.Identity).Take(15).ToArray();
        foreach (var card in list)
        {
            cards.SelectedItem = card;
            add.PerformClick();
            add.PerformClick();
        }
        if (!save.Enabled) throw new InvalidOperationException("cannot use a complete deck: " + message.Text);
        string before = preview.Text;
        selected.SelectedIndex = 1;
        down.PerformClick();
        if (before == preview.Text) throw new InvalidDataException("order digest unchanged");
        remove.PerformClick();
        if (save.Enabled) throw new InvalidOperationException("incomplete deck accepted");
        SaveDeck(false, false);
        if (saved.SelectedItem is not LocalDeckLibrary.Saved stored || stored.Complete || stored.Deck.Cards.Count != 29)
            throw new InvalidOperationException("draft missing");
        search.Text = list[0].Card.Id;
        cards.SelectedItem = available.Single(c => c.Card.Id == list[0].Card.Id);
        add.PerformClick();
        search.Clear();
        if (!save.Enabled) throw new InvalidOperationException(message.Text);
        capture(this, "editor");
        save.PerformClick();
        return Result ?? throw new InvalidOperationException("no saved deck");
    }
}

internal sealed partial class RoomEditor
{
    internal void EnableDraft(bool heroes)
    {
        if (heroes) heroDraft.Checked = true;
        else draft.Checked = true;
    }
}

internal sealed partial class GameTable
{
    internal void AutoPlay()
    {
        if (busy) throw new InvalidOperationException("not ready for input");
        if (swap.Count != 0) swap.First().Value.Checked = true;
        if (options.Items.Count == 0)
        {
            if (!end.Enabled) throw new InvalidOperationException("no action");
            end.PerformClick();
            return;
        }
        var best = options.Items.Cast<ActionRow>().OrderBy(r => r.Action.Kind switch
        {
            ClientActionKind.Attack => 0, ClientActionKind.PlayCard => 1, ClientActionKind.HeroPower => 2, _ => 3
        }).ThenBy(r => r.Action.TargetEntityId == state!.PlayerView!.Opponent.Hero.EntityId ? 0 : 1).First();
        options.SelectedItem = best;
        if (!apply.Enabled) throw new InvalidOperationException("disabled");
        apply.PerformClick();
    }
}

internal sealed partial class ProofInspector
{
    protected override bool ShowWithoutActivation => true;
    internal void CheckDisplay()
    {
        previous.PerformClick();
        if (!caption.Text.Contains("已洗牌")) throw new InvalidOperationException("missing shuffle");
        previous.PerformClick();
        if (!caption.Text.Contains("双方提交")) throw new InvalidOperationException("missing submission");
        follow.PerformClick();
        if (!caption.Text.Contains("已发牌")) throw new InvalidOperationException("missing deal");
        if (digest.Lines.Count(s => s.Contains("SHA-256")) != 4 || digest.Lines.Count(s => s.Contains("MD5")) != 4
            || digest.Lines.Count(s => s.EndsWith(new string('*', 32))) != 8
            || digest.Lines.Count(s => s.Contains("MD5") && s.EndsWith(new string('*', 16))) != 4)
            throw new InvalidOperationException("proof display");
        open.Checked = true;
        size.Value = 11;
        corner.SelectedIndex = 2;
        if (DisplaySettings.Load(path) != new DisplaySettings(true, 2, 11)) throw new InvalidDataException("preferences");
        open.Checked = false;
    }
}
