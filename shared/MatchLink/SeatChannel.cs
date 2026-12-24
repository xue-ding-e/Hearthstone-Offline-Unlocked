#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoloStone.DeckProofs;

namespace SoloStone.MatchLink;

// These are display strings and indexes into an already validated set of moves.
// The game process does not open a socket or receive a server address, credential or private journal.
public sealed record SeatOption(string Text, string Hint, bool Mulligan, bool Concede);
public sealed record SeatFrame(Guid Nonce, Guid Match, int Seat, long Version, string Caption, string[] Rows,
    string[] Offers, SeatOption[] Options, DeckProof Proof);
public sealed record SeatInput(Guid Nonce, Guid Match, long Version, int Option, int ReplaceBits);

public static partial class SeatChannel
{
    public const string Folder = "MatchLab";
    public const string Display = "seat.view";
    public const string Request = "seat.move";
    private const int ViewSchema = 0x53565301;
    private const int MoveSchema = 0x534d5301;
    private const int MaximumBytes = 1024 * 1024;
    private const int MaxOptions = 4096;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    private static void PathCheck(string directory)
    {
#if SOLOSTONE_PLUGIN
        // The launcher verified the full path before creating the AppContainer. Inside it, only the
        // installed copy is visible. Require its exact reports directory, then check every component
        // through the trusted install root using the same boundary as the game save guard.
        string? root = global::InstallerRuntime.SandboxRoot;
        if (string.IsNullOrEmpty(root) ||
            !global::SoloStone.Safety.Same(Path.GetFullPath(directory), Path.Combine(root!, "reports", Folder)))
            throw new InvalidDataException("wrong_link_directory");
        global::SoloStone.Safety.NoLinks(directory);
#else
        for (var info = new DirectoryInfo(directory); info != null; info = info.Parent)
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("linked_folder");
#endif
    }

    private static void Write(string directory, string name, Action<BinaryWriter> encode)
    {
        PathCheck(directory);
        var file = Path.Combine(directory, name);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(stream, Utf8))
            {
                encode(writer);
                if (stream.Length > MaximumBytes) throw new InvalidDataException("oversized_frame");
            }
            if (File.Exists(file))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("linked_file");
                File.Replace(temp, file, null);
            }
            else File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static T Read<T>(string directory, string name, int schema, Func<BinaryReader, T> decode)
    {
        PathCheck(directory);
        string file = Path.Combine(directory, name);
        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("linked_file");
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > MaximumBytes) throw new InvalidDataException("oversized_frame");
        using var input = new BinaryReader(stream, Utf8);
        if (input.ReadInt32() != schema) throw new InvalidDataException("wrong_schema");
        var value = decode(input);
        if (stream.Position != stream.Length) throw new InvalidDataException("trailing_bytes");
        return value;
    }

    private static void Text(BinaryWriter output, string s)
    {
        var bytes = Utf8.GetBytes(s);
        if (bytes.Length > 4096) throw new InvalidDataException("text_too_long");
        output.Write((ushort)bytes.Length);
        output.Write(bytes);
    }

    private static string Text(BinaryReader input)
    {
        int size = input.ReadUInt16();
        if (size > 4096) throw new InvalidDataException("text_too_long");
        byte[] bytes = input.ReadBytes(size);
        if (bytes.Length != size) throw new EndOfStreamException();
        return Utf8.GetString(bytes);
    }

    private static T[] ArrayOf<T>(BinaryReader input, int max, Func<T> next)
    {
        int count = input.ReadInt32();
        if (count < 0 || count > max) throw new InvalidDataException("invalid_count");
        var results = new T[count];
        for (int i = 0; i < count; i++) results[i] = next();
        return results;
    }

    private static void Validate(SeatFrame view)
    {
        if (view.Nonce == Guid.Empty || view.Match == Guid.Empty || view.Seat is not (1 or 2) ||
            view.Version < 0 || view.Rows.Length > 32 || view.Offers.Length > 10 || view.Options.Length > MaxOptions ||
            !view.Proof.IsPlayerSafe() || view.Proof.Version > view.Version)
            throw new InvalidDataException("invalid_player_frame");
    }

    public static void Publish(string directory, SeatFrame view)
    {
        Validate(view);
        Write(directory, Display, writer =>
        {
            writer.Write(ViewSchema);
            writer.Write(view.Nonce.ToByteArray());
            writer.Write(view.Match.ToByteArray());
            writer.Write(view.Seat);
            writer.Write(view.Version);
            Text(writer, view.Caption);
            writer.Write(view.Rows.Length);
            foreach (var row in view.Rows) Text(writer, row);
            writer.Write(view.Offers.Length);
            foreach (var name in view.Offers) Text(writer, name);
            writer.Write(view.Options.Length);
            foreach (var option in view.Options)
            {
                Text(writer, option.Text);
                Text(writer, option.Hint);
                writer.Write(option.Mulligan);
                writer.Write(option.Concede);
            }
            writer.Write(view.Proof.Revision);
            writer.Write(view.Proof.Version);
            Text(writer, view.Proof.Stage);
            foreach (var d in view.Proof.Digests)
            {
                Text(writer, d.Scope);
                Text(writer, d.Sha256);
                Text(writer, d.Md5);
                Text(writer, d.SaltPreview);
            }
        });
    }

    public static SeatFrame ReadView(string directory) => Read(directory, Display, ViewSchema, input =>
    {
        Guid nonce = new Guid(input.ReadBytes(16)), match = new Guid(input.ReadBytes(16));
        int seat = input.ReadInt32();
        long version = input.ReadInt64();
        string caption = Text(input);
        var rows = ArrayOf(input, 32, () => Text(input));
        var offers = ArrayOf(input, 10, () => Text(input));
        var options = ArrayOf(input, MaxOptions,
            () => new SeatOption(Text(input), Text(input), input.ReadBoolean(), input.ReadBoolean()));
        long revision = input.ReadInt64(), issued = input.ReadInt64();
        string stage = Text(input);
        var digests = new DeckDigest[4];
        for (int i = 0; i < 4; i++) digests[i] = new DeckDigest(Text(input), Text(input), Text(input), Text(input));
        var frame = new SeatFrame(nonce, match, seat, version, caption, rows, offers, options,
            new DeckProof(revision, issued, stage, digests));
        Validate(frame);
        return frame;
    });

    public static bool Accepts(SeatFrame view, SeatInput input) =>
        view.Nonce == input.Nonce && view.Match == input.Match && view.Version == input.Version &&
        input.Option >= 0 && input.Option < view.Options.Length && input.ReplaceBits >= 0 &&
        input.ReplaceBits < (1 << view.Offers.Length) && (input.ReplaceBits == 0 || view.Options[input.Option].Mulligan);

    public static void Submit(string directory, SeatFrame view, int index, int mask)
    {
        var intent = new SeatInput(view.Nonce, view.Match, view.Version, index, mask);
        if (!Accepts(view, intent)) throw new InvalidDataException("invalid_selection");
        Write(directory, Request, writer =>
        {
            writer.Write(MoveSchema);
            writer.Write(intent.Nonce.ToByteArray());
            writer.Write(intent.Match.ToByteArray());
            writer.Write(intent.Version);
            writer.Write(intent.Option);
            writer.Write(intent.ReplaceBits);
        });
    }

    public static SeatInput ReadInput(string directory) => Read(directory, Request, MoveSchema, input =>
        new SeatInput(new Guid(input.ReadBytes(16)), new Guid(input.ReadBytes(16)), input.ReadInt64(), input.ReadInt32(), input.ReadInt32()));
}
