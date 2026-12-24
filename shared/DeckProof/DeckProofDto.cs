using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStone.DeckProofs;

// This is the only receipt representation in the player protocol. A is always seat one.
public sealed record DeckDigest(string Scope, string Sha256, string Md5, string SaltPreview)
{
    public static string Mask(string value) => value.Substring(0, value.Length / 2) + new string('*', value.Length / 2);

    public bool IsMasked()
    {
        bool Valid(string value, int length) => value != null && value.Length == length &&
            value.Take(length / 2).All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') &&
            value.Skip(length / 2).All(c => c == '*');
        return Valid(Sha256, 64) && Valid(Md5, 32) && Valid(SaltPreview, 64);
    }
}

public sealed record DeckProof(long Revision, long Version, string Stage, IReadOnlyList<DeckDigest> Digests)
{
    public bool IsPlayerSafe() => Revision >= 0 && Version >= 0 && Digests != null && Digests.Count == 4 &&
        Digests.All(d => d != null && d.IsMasked()) && Digests.Select(d => d.Scope).SequenceEqual(new[] { "A", "B", "AB", "BA" })
        && Stage is "submitted" or "shuffled" or "dealt" or "mulligan" or "changed" or "draft";
}
