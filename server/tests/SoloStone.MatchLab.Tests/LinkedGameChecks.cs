using SoloStone.MatchLink;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using System.Diagnostics;

namespace SoloStone.MatchLab;
internal sealed partial class SeatForm
{
    // Opt-in UI proof with an operator-owned disposable game copy. Both simulated peers stay on loopback.
    // The operator sends one deck from the real F6 panel and confirms the opening selection in F9.
    internal static void RequirePrivateGame()
    {
        var folder = Environment.GetEnvironmentVariable("HOU_PRIVATE_COPY");
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) ||
            new DirectoryInfo(folder).Name != "SoloStoneMods" || new DirectoryInfo(folder).Parent?.Name != "work" ||
            !File.Exists(Path.Combine(folder, "install.json"))) throw new InvalidOperationException("Private kit required.");
        string expected = Path.Combine(folder, "client", "Hearthstone.exe");
        var running = Process.GetProcessesByName("Hearthstone");
        try
        {
            if (running.Length != 1 || !string.Equals(running[0].MainModule?.FileName, expected,
                StringComparison.OrdinalIgnoreCase) || running[0].MainWindowHandle == IntPtr.Zero)
                throw new InvalidOperationException("Start only the dedicated game window first.");
        }
        finally { foreach (var p in running) p.Dispose(); }
        _ = SeatLink.Folder;
    }

    internal static async Task CheckPrivateGame(SeatForm a, SeatForm b, string root, CancellationToken ct)
    {
        async Task WaitFor(Func<bool> f, string step, int seconds = 90)
        {
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end) { if (f()) return; await Task.Delay(90,ct); }
            throw new InvalidOperationException("private acceptance did not complete: " + step);
        }
        await WaitFor(() => a.enter.Enabled && b.deck.Items.Count > 1 && a.connected && b.connected, "first connection",50);
        a.nickname.Text="测试席甲";
        b.nickname.Text="测试席乙";
        await a.RegisterPlayer();
        await b.RegisterPlayer();
        await WaitFor(()=> a.self != null && b.self != null,"verified presence",20);
        a.linkGame.Checked=true;
        if (a.link==null) throw new InvalidOperationException("link missing");
        await a.RequestPeople();
        await WaitFor(()=>a.players.Count==1 && a.players[0].Id==b.self!.Id,"online peer",20);
        await WaitFor(()=>File.Exists(Path.Combine(SeatLink.Folder,SeatChannel.LobbyDisplay)),"link display",15);
        Console.WriteLine("LIVE_FIXTURE_READY two simulated identities, awaiting F6 + right + D");
        await WaitFor(()=> (a.deck.SelectedItem as DeckItem)?.Deck.Id=="linked" || a.linkNotice.Length>0,
            "in-game selection",240);
        if ((a.deck.SelectedItem as DeckItem)?.Deck.Id!="linked") throw new InvalidOperationException("Rejected game selection: " + a.linkNotice);
        var linked = ((DeckItem)a.deck.SelectedItem!).Deck;
        Console.WriteLine("LIVE_DECK_ACCEPTED cards=" + linked.Cards.Count);
        if (a.invitation == null && a.pending == null) await a.InviteSelected(b.self!.Id);
        await WaitFor(()=>a.invitation!=null&&b.Receiving&&b.acceptChallenge.Enabled,"direct offer",25);
        if(b.invitation!.From.Id!=a.self!.Id || b.invitation.To.Id!=b.self!.Id) throw new InvalidDataException("target mismatch");
        await b.AnswerInvitation(true);
        await WaitFor(()=>a.client?.State?.Phase=="mulligan" && b.client?.State?.Phase=="mulligan" && a.pending==null && b.pending==null, "mulligan",30);
        var match=Guid.Parse(a.saved!.MatchId);
        if (a.saved.Seat!=1 || b.saved!.Seat!=2) throw new InvalidDataException("wrong binding");
        Console.WriteLine("LIVE_MULLIGAN_READY awaiting F9 + enter");
        b.board.AutoPlay();
        await WaitFor(()=>a.client!.State!.Version>=1&&b.client!.State!.Version>=1,"in-game mulligan",180);
        Console.WriteLine("LIVE_MULLIGAN_ACCEPTED");
        for(int n=0;n<400 && !a.ended;n++)
        {
            var state=a.client!.State!;
            var current=state.ActiveSeat==1?a:b;
            current.board.AutoPlay();
            await WaitFor(()=>a.client.State!.Version>state.Version && a.client.State.Version==b.client!.State!.Version &&
                a.pending==null&&b.pending==null,"in-game companion turn",15);
            if(a.client.State!.PublicHash!=b.client!.State!.PublicHash) throw new InvalidOperationException("state differs");
        }
        if(!a.ended || !b.ended)throw new InvalidOperationException("no winner");
        var journal = new MatchJournal(Path.Combine(root, "runtime"));
        var replay=MatchJournal.Verify(journal.PathFor(match),new RulesetCatalog());
        foreach(var side in new[]{a,b}) ReceiptVerifier.Compare(replay,Path.Combine(root,"receipts",side.seatName,match.ToString("N")+".jsonl"));
        var header=System.Text.Json.JsonSerializer.Deserialize<MatchHeader>(File.ReadLines(journal.PathFor(match)).First(),ProtocolJson.Options)!;
        if(!header.First.DeckCardIds.SequenceEqual(linked.Cards))throw new InvalidDataException("linked deck differs at server");
        Console.WriteLine("PASS actual shared game deck, desktop direct challenge, real seat channel mulligan, game actions="+a.client!.State!.Version+" receipts="+replay.CompletedOpenings().Count+" and both replays");
    }
}
