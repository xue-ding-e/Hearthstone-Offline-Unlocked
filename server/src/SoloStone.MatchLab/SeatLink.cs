using SoloStone.MatchLink;
using SoloStone.Server.Protocol;

namespace SoloStone.MatchLab;

// A companion can publish exactly one seat to an explicitly enabled local modded copy.
// The ordinary text display and the optional board share one exclusive local seat lease.
internal sealed class SeatLink : IDisposable
{
    private readonly string directory;
    internal BoardLink Board { get; }
    private readonly FileStream lease;
    private SeatFrame? frame;
    private LegalActionDto[] moves = [];
    private StateSnapshotDto? last;
    private LobbyFrame? lobby;
    private DateTime lobbyPulse;
    private string? activeContext;
    private bool enabled;
    private DateTime heartbeat;
    internal static string Folder
    {
        get
        {
            var privateRoot = Environment.GetEnvironmentVariable("HOU_PRIVATE_COPY");
            if (string.IsNullOrEmpty(privateRoot)) return Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "SoloStoneMods", "reports", SeatChannel.Folder);
            if (!Path.IsPathFullyQualified(privateRoot) || privateRoot.StartsWith(@"\\", StringComparison.Ordinal))
                throw new InvalidDataException("invalid_kit_root");
            var dir = new DirectoryInfo(privateRoot);
            if (dir.Name != "SoloStoneMods" || dir.Parent?.Name != "work" || dir.Parent.Parent == null ||
                !File.Exists(Path.Combine(dir.Parent.Parent.FullName, "kit.json")) ||
                !File.Exists(Path.Combine(dir.FullName, "client", ".solostone-client")))
                throw new InvalidDataException("invalid_kit_layout");
            return Path.Combine(dir.FullName, "reports", SeatChannel.Folder);
        }
    }

    internal LobbyInput? PollLobby(LobbyFrame? next, string? context)
    {
        if (next == null)
        {
            if (lobby != null) ClearLobby();
            return null;
        }
        // Refreshes keep their nonce unless the underlying IDs, restrictions, selection or prompt changed.
        bool same = lobby != null && context == activeContext &&
            next with { Nonce = lobby.Nonce, Targets = lobby.Targets } == lobby &&
            next.Targets.SequenceEqual(lobby.Targets);
        if (!same || (DateTime.UtcNow - lobbyPulse).TotalSeconds >= 2)
        {
            if (!same) lobby = next;
            SeatChannel.PublishLobby(directory, lobby!);
            activeContext = context;
            lobbyPulse = DateTime.UtcNow;
        }
        var path = Path.Combine(directory, SeatChannel.LobbyRequest);
        if (!File.Exists(path)) return null;
        LobbyInput input;
        try { input = SeatChannel.ReadLobbyInput(directory); }
        finally { File.Delete(path); }
        if (!SeatChannel.AcceptsLobby(lobby!, input)) return null;
        ClearLobby();
        return input;
    }

    private void ClearLobby()
    {
        lobby = null;
        activeContext = null;
        File.Delete(Path.Combine(directory, SeatChannel.LobbyDisplay));
        File.Delete(Path.Combine(directory, SeatChannel.LobbyRequest));
    }

    internal SeatLink(string path)
    {
        directory = Path.GetFullPath(path);
        Board = new BoardLink(directory);
        for (var parent = new DirectoryInfo(directory); parent != null; parent = parent.Parent)
            if (parent.Exists && (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("本机连接目录不能是链接。");
        Directory.CreateDirectory(directory);
        lease = new FileStream(Path.Combine(directory, "controller.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        Invalidate();
    }

    private void Invalidate()
    {
        Board.DetachBoard();
        ClearLobby();
        frame = null;
        last = null;
        moves = [];
        File.Delete(Path.Combine(directory, SeatChannel.Display));
        File.Delete(Path.Combine(directory, SeatChannel.Request));
    }

    internal ClientActionDto? Poll(GameTable table, StateSnapshotDto? state, bool ready)
    {
        if (state?.PlayerView == null)
        {
            if (frame != null) Invalidate();
            return null;
        }
        if (!ReferenceEquals(state, last) || frame == null || ready != enabled)
        {
            (frame, moves) = table.Project(ready);
            SeatChannel.Publish(directory, frame);
            heartbeat = DateTime.UtcNow;
            last = state;
            enabled = ready;
        }
        else if ((DateTime.UtcNow - heartbeat).TotalSeconds >= 2)
        {
            SeatChannel.Publish(directory, frame);
            heartbeat = DateTime.UtcNow;
        }
        var path = Path.Combine(directory, SeatChannel.Request);
        if (!File.Exists(path)) return null;
        SeatInput request;
        try { request = SeatChannel.ReadInput(directory); }
        finally { File.Delete(path); }
        if (!ready || !SeatChannel.Accepts(frame, request)) return null;
        var action = moves[request.Option].Intent();
        // Make this nonce single-use even if the server rejects the action without advancing the version.
        last = null;
        return action.Kind != ClientActionKind.Mulligan ? action : action with
        {
            MulliganEntityIds = state.PlayerView.MulliganOffer.Where((_, i) => (request.ReplaceBits & (1 << i)) != 0).ToArray()
        };
    }

    public void Dispose()
    {
        try { Invalidate(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        finally { lease.Dispose(); }
    }
}
