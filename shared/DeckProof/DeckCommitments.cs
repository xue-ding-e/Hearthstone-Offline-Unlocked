using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SoloStone.DeckProofs;

// These types belong to the authority. Only DeckProof crosses the live connection.
public sealed record DeckCard(int EntityId, string CardId);
public sealed record DeckOrder(IReadOnlyList<DeckCard> A, IReadOnlyList<DeckCard> B)
{
    public bool SameAs(DeckOrder other) => A.SequenceEqual(other.A) && B.SequenceEqual(other.B);
}

public sealed record OperatorDigest(string Scope, string Sha256, string Md5, string Salt)
{
    public DeckDigest ForPlayer() => new(Scope, DeckDigest.Mask(Sha256), DeckDigest.Mask(Md5), DeckDigest.Mask(Salt));
}

public sealed record DeckOpening(DeckOrder Order, DeckProof Proof, IReadOnlyList<OperatorDigest> OperatorDigests);

public static class DeckCommitments
{
    private static readonly string[] Scopes = ["A", "B", "AB", "BA"];

    // Each scope and revision gets an independent salt. The private root is never an engine seed.
    public static DeckOpening Create(Guid match, string ruleset, long revision, long version, string stage,
        DeckOrder order, byte[] secret)
    {
        if (secret.Length != 32) throw new ArgumentException("Expected a private 32-byte key.", nameof(secret));
        var digests = new DeckDigest[4];
        var full = new OperatorDigest[4];
        for (int i = 0; i < Scopes.Length; i++)
        {
            string scope = Scopes[i];
            using var derive = new HMACSHA256(secret);
            byte[] salt = derive.ComputeHash(Encoding.UTF8.GetBytes(
                FormattableString.Invariant($"solostone-decks/v1/{match:N}/{revision}/{scope}")));
            full[i] = Digest(match, ruleset, revision, version, stage, scope, order, salt);
            digests[i] = full[i].ForPlayer();
        }
        return new(order, new(revision, version, stage, Array.AsReadOnly(digests)), Array.AsReadOnly(full));
    }

    public static bool Verify(Guid match, string ruleset, DeckOpening opening)
    {
        var proof = opening.Proof;
        if (opening.OperatorDigests.Count != 4 || !proof.IsPlayerSafe()) return false;
        for (int i = 0; i < Scopes.Length; i++)
        {
            string salt = opening.OperatorDigests[i].Salt;
            if (salt is not { Length: 64 } || !salt.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')) return false;
            var computed = Digest(match, ruleset, proof.Revision, proof.Version, proof.Stage, Scopes[i],
                opening.Order, Enumerable.Range(0, 32).Select(n => Convert.ToByte(salt.Substring(n * 2, 2), 16)).ToArray());
            if (computed != opening.OperatorDigests[i] || computed.ForPlayer() != proof.Digests[i]) return false;
        }
        return true;
    }

    public static byte[] CreateSecret()
    {
        byte[] secret = new byte[32];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(secret);
        return secret;
    }

    private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();

    private static OperatorDigest Digest(Guid match, string ruleset, long revision, long version, string stage,
        string scope, DeckOrder decks, byte[] salt)
    {
        // Length-prefix UTF-8 strings, integer ids and deck sizes. No sorting, ambiguous joins or platform encodings.
        using var stream = new MemoryStream();
        void Number(long value)
        {
            for (int shift = 56; shift >= 0; shift -= 8)
                stream.WriteByte(unchecked((byte)(value >> shift)));
        }
        void Text(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            Number(bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }

        Text("solostone-decks/v1");
        Text(match.ToString("N"));
        Text(ruleset);
        Number(revision);
        Number(version);
        Text(stage);
        Text(scope);
        stream.Write(salt, 0, salt.Length);
        foreach (char label in scope)
        {
            var order = label == 'A' ? decks.A : decks.B;
            Number(order.Count);
            foreach (var card in order)
            {
                Number(card.EntityId);
                Text(card.CardId);
            }
        }
        var bytes = stream.GetBuffer();
        int count = checked((int)stream.Length);
        using var sha = SHA256.Create();
        using var md5 = MD5.Create();
        // SHA-256 is the primary commitment. MD5 is displayed only as a second, legacy checksum.
        return new(scope, Hex(sha.ComputeHash(bytes, 0, count)), Hex(md5.ComputeHash(bytes, 0, count)),
            Hex(salt));
    }
}
