using System.Net;
using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Host;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.Platform;

// A realm owns one listener, one pinned set of formats and a private journal directory.
// Only this process can change the platform policy. Existing rooms retain the policy they were created with.
public sealed partial class PlatformService : IDisposable
{
    private readonly object gate = new();
    private readonly string root;
    private readonly FileStream lease;
    private readonly Dictionary<string, Instance> realms = new(StringComparer.Ordinal);
    private readonly DateTimeOffset started = DateTimeOffset.UtcNow;
    private readonly RulesetCatalog catalog = new();
    private readonly string configFile;
    private readonly IBoardFactory? projection;

    private sealed class Instance(RealmSettings settings) : IDisposable
    {
        internal RealmSettings Settings = settings;
        internal GameServer? Host;
        internal Task? Runner;
        internal string? Problem;
        internal bool Running => Host != null && Runner is { IsCompleted: false };
        public void Dispose()
        {
            Host?.Dispose();
            if (Runner != null)
            {
                try { Runner.GetAwaiter().GetResult(); }
                catch (Exception e) when (e is not OutOfMemoryException) { Problem = e.GetBaseException().GetType().Name; }
            }
            Runner = null;
            Host = null;
        }
    }

    public PlatformService(PlatformSettings settings, IBoardFactory? projection = null)
    {
        this.projection = projection;
        root = Path.GetFullPath(settings.Directory);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(root);
        else Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        lease = new FileStream(Path.Combine(root, ".platform.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        configFile = Path.Combine(root, "platform.json");
        try
        {
            if (!File.Exists(configFile))
            {
                var rulesets = catalog.Supported.ToArray();
                Add(new("primary", "主对战区", settings.Bind, settings.Port, rulesets, new()));
                return;
            }
            var rows = JsonSerializer.Deserialize<RealmSettings[]>(File.ReadAllText(configFile), ProtocolJson.Options);
            if (rows == null || rows.Length is < 1 or > 24) throw new InvalidDataException("invalid_platform_configuration");
            foreach (var row in rows)
            {
                Validate(row);
                var instance = new Instance(row);
                realms.Add(row.Id, instance);
                if (!row.Enabled) continue;
                try { Start(instance); }
                catch (Exception ex) when (ex is MatchException or System.Net.Sockets.SocketException or IOException)
                {
                    instance.Problem = ex is MatchException problem ? problem.Code : ex.GetType().Name;
                    instance.Dispose();
                }
            }
        }
        catch { Dispose(); throw; }
    }

    private static void Validate(RealmSettings row)
    {
        if (row == null || row.Id is not { Length: >= 1 and <= 32 } || row.Id.Any(c => c is not (>= 'a' and <= 'z'
            or >= '0' and <= '9' or '-' or '_')) || string.IsNullOrWhiteSpace(row.Name) || row.Name.Length > 60
            || row.Name.Any(char.IsControl) || row.Port is < 0 or > 65535 || row.ReconnectSeconds is < 0 or > 600 ||
            row.Rulesets is not { Length: > 0 and <= 16 } || row.Rules == null
            || !IPAddress.TryParse(row.Bind, out var address) || !ServerOptions.PrivateNetwork(address))
            throw new MatchException("invalid_realm");
    }

    private string Data(string realm) => Path.Combine(root, "matches", realm);
    private Instance Get(string id) => realms.TryGetValue(id, out var instance) ? instance : throw new MatchException("realm_not_found");
    private void Start(Instance instance)
    {
        var row = instance.Settings;
        if (instance.Running) return;
        instance.Dispose();
        var host = new GameServer(new(IPAddress.Parse(row.Bind), row.Port, Data(row.Id),
            row.ReconnectSeconds, row.Rules, row.Rulesets), projection);
        try
        {
            host.Configure(row.Rules, row.Accepting);
            host.Start();
            instance.Runner = Task.Run(() => host.RunAsync());
            instance.Host = host;
            instance.Problem = null;
            instance.Settings = row with { Enabled = true, Rules = host.Policy, Rulesets = host.Rulesets.ToArray() };
        }
        catch { host.Dispose(); throw; }
    }

    private void Save()
    {
        string temp = configFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(realms.Values.Select(r => r.Settings), ProtocolJson.Options));
            File.Move(temp, configFile, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Add(RealmSettings settings)
    {
        Validate(settings);
        lock (gate)
        {
            if (realms.Count >= 24 || realms.ContainsKey(settings.Id)) throw new MatchException("duplicate_or_excess_realm");
            var instance = new Instance(settings);
            try
            {
                Start(instance);
                realms.Add(settings.Id, instance);
                Save();
            }
            catch
            {
                realms.Remove(settings.Id);
                instance.Dispose();
                throw;
            }
        }
    }

    public void ChangeRules(string id, RuleUpdate update)
    {
        lock (gate)
        {
            var instance = Get(id);
            if (!instance.Running) throw new MatchException("realm_stopped");
            if (update?.Rules == null) throw new MatchException("missing_rules");
            var before = instance.Settings;
            instance.Host!.Configure(update.Rules, update.Accepting);
            instance.Settings = before with { Rules = instance.Host.Policy, Accepting = update.Accepting };
            try { Save(); }
            catch
            {
                instance.Settings = before;
                instance.Host.Configure(before.Rules, before.Accepting);
                throw;
            }
        }
    }

    public void Power(string id, bool enabled)
    {
        lock (gate)
        {
            var instance = Get(id);
            if (enabled) Start(instance);
            else
            {
                if (instance.Running)
                {
                    var host = instance.Host!;
                    host.Configure(host.Policy, false);
                    if (host.ActiveRooms.Any(r => r.Phase != "finished"))
                    {
                        host.Configure(host.Policy, instance.Settings.Accepting);
                        throw new MatchException("active_rooms");
                    }
                }
                instance.Dispose();
                instance.Settings = instance.Settings with { Enabled = false };
            }
            Save();
        }
    }

    public PlatformView Snapshot()
    {
        lock (gate)
        {
            return new(ProtocolConstants.CurrentVersion, catalog.Supported, realms.Values.Select(instance =>
                new RealmView(instance.Settings, instance.Running, instance.Running ? instance.Host!.LocalEndpoint.ToString() : null,
                    instance.Host?.ConnectionCount ?? 0, instance.Host?.ActiveRooms ?? [], instance.Problem ??
                    (instance.Runner?.IsFaulted == true ? "host_faulted" : null),
                    instance.Host?.OnlineCount ?? 0, instance.Host?.ChallengeCount ?? 0)).ToArray(),
                catalog.Identity(MatchMode.StandardCasual).EngineBuild, started);
        }
    }

    private GameServer ActiveHost(string realm)
    {
        var instance = Get(realm);
        if (!instance.Running) throw new MatchException("realm_offline");
        return instance.Host!;
    }

    public PairingDesk Pairings(string realm) { lock (gate) return ActiveHost(realm).Pairings(); }
    public PairingView Pair(string realm, PairPlayersRequest request) { lock (gate) return ActiveHost(realm).Schedule(request); }
    public PairingView CancelPair(string realm, Guid id) { lock (gate) return ActiveHost(realm).CancelPairing(id.ToString("N")); }

    public OperatorView Inspect(string realm, Guid id, bool reveal, int? revision)
    {
        lock (gate)
        {
            var live = Get(realm).Host?.Inspect(id, reveal, revision);
            if (live != null) return live;
        }
        return Replay(realm, id).Inspect(reveal, revision);
    }

    public GameSession Replay(string realm, Guid id)
    {
        lock (gate) Get(realm);
        string file = new MatchJournal(Data(realm)).PathFor(id);
        if (!File.Exists(file)) throw new MatchException("match_not_found");
        return MatchJournal.Verify(file, catalog);
    }

    public IReadOnlyList<ArchivedMatch> History(string realm)
    {
        lock (gate) Get(realm);
        var results = new List<ArchivedMatch>();
        foreach (var file in new DirectoryInfo(Data(realm)).EnumerateFiles("*.jsonl")
            .OrderByDescending(f => f.LastWriteTimeUtc).Take(100))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out Guid id)) continue;
            try
            {
                using var reader = new StreamReader(new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                var head = JsonSerializer.Deserialize<MatchHeader>(reader.ReadLine() ?? "", ProtocolJson.Options);
                if (head == null || head.MatchId != id) continue;
                string? last = null;
                while (reader.ReadLine() is string row) last = row;
                var final = last == null ? null : JsonSerializer.Deserialize<ReplayRecord>(last, ProtocolJson.Options);
                results.Add(new(id, file.LastWriteTimeUtc, JsonNamingPolicy.SnakeCaseLower.ConvertName(head.Mode.ToString()),
                    head.Ruleset.RulesetId, final?.EndReason == null ? "incomplete" : "finished", head.First.DisplayName,
                    head.Second.DisplayName, final?.WinnerSeat, final?.VersionAfter ?? 0));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            { results.Add(new(id, file.LastWriteTimeUtc, "", "", "unreadable", "", "", null, 0)); }
        }
        return results;
    }

    public IReadOnlyList<RankLine> Standings(string realm)
    {
        lock (gate) Get(realm);
        return new MatchJournal(Data(realm)).Standings();
    }

    public void Dispose()
    {
        lock (gate)
        {
            foreach (var realm in realms.Values) realm.Dispose();
            lease.Dispose();
        }
    }
}
