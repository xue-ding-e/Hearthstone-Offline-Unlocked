using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.MatchLab;

// One file per local draft. Standard and Standard Ranked deliberately share the same deck library.
internal sealed class LocalDeckLibrary(string seat)
{
    public sealed record Saved(string RulesetId, PresetDto Deck, bool Complete)
    {
        public override string ToString() => $"{(Complete ? "" : "[草稿] ")}{LabStyle.Hero(Deck.HeroId)} · {Deck.Name}";
    }

    private readonly string directory = Path.Combine(DisplaySettings.Root, "decks", seat);
    private string PathFor(string id) => Path.Combine(directory, Guid.ParseExact(id, "N").ToString("N") + ".json");

    internal Saved Save(string ruleset, PresetDto deck, bool complete)
    {
        Directory.CreateDirectory(directory);
        string title = deck.Name.Trim();
        if (title.Length is < 1 or > 48 || title.Any(char.IsControl)) throw new MatchException("invalid_deck_name");
        string id = string.IsNullOrEmpty(deck.Id) ? Guid.NewGuid().ToString("N") : deck.Id;
        var saved = new Saved(ruleset, deck with { Id = id, Name = title }, complete);
        string path = PathFor(id);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(saved, ProtocolJson.Options));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return saved;
    }

    internal void Archive(Saved deck)
    {
        string path = PathFor(deck.Deck.Id);
        var trash = Directory.CreateDirectory(Path.Combine(directory, "archive"));
        File.Move(path, Path.Combine(trash.FullName, deck.Deck.Id + "-" + DateTime.UtcNow.Ticks + ".json"));
    }

    internal List<Saved> Read(string ruleset, Action<string> warn)
    {
        var list = new List<Saved>();
        if (!Directory.Exists(directory)) return list;
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                try
                {
                    if (new FileInfo(path).Length > 65536) throw new InvalidDataException();
                    var item = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path), ProtocolJson.Options);
                    if (item?.Deck is not { Cards.Count: <= 40, Name.Length: > 0 and <= 48, HeroId.Length: > 0 }
                        || item.Deck.Id != Path.GetFileNameWithoutExtension(path) || !Guid.TryParseExact(item.Deck.Id, "N", out _)
                        || item.Deck.Cards.Any(c => !GameSession.ValidId(c))
                        || item.Deck.Sideboards?.Any(p => !GameSession.ValidId(p.Key) || p.Value == null ||
                            p.Value.Length > 3 || p.Value.Any(c => !GameSession.ValidId(c))) == true)
                        throw new InvalidDataException();
                    if (item.RulesetId == ruleset) list.Add(item);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                { warn("一份本地套牌无法读取，已保留原文件。"); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { warn("无法读取本地套牌目录。"); }
        return list;
    }
}
