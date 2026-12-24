using System;
using System.Collections.Generic;
using System.IO;
using MiniJSON;

// End-of-run rewards by bosses defeated and battle XP by boss round, from data/runs/rewards-v1.json.
// Entry is free and death is sudden, so the curve pays nothing for a boss-less run: starting and retiring cannot farm it.
// The table holds 1x (Standard pace) amounts; the paying profile's grind tier scales gold and dust exactly as DraftRules
// scales an Arena reward. Paid receipts keep their own amounts (LocalRunRewardReceipt), so retuning this file never
// rewrites what a finished run was paid.
public sealed class RunRewardTable
{
    public const string ResourceName = "SoloStone.RunRewards.rewards-v1.json";

    public static RunRewardTable Rewards(int version = 1) =>
        version == 1 ? table.Value : throw new InvalidOperationException("Unknown run reward table version.");
    private static readonly Lazy<RunRewardTable> table = new Lazy<RunRewardTable>(() => FromResource(ResourceName));

    public int Version { get; }
    private readonly int[][] rows;   // per bosses defeated 0..MaxBosses: gold, dust, packs
    private readonly (int Hero, int Pet)[] fightXp; // rounds 1..N

    private RunRewardTable(int version, int[][] rows, (int Hero, int Pet)[] fightXp)
    {
        Version = version;
        this.rows = rows;
        this.fightXp = fightXp;
    }

    public int MaxBosses => rows.Length - 1;

    // The raw per-row bound of the data format. It is also what a paid receipt must fit after pace scaling: LocalProfile's
    // receipt validation allows the same amount (MaximumRunRewardAmount there; the suites compile this file without it, so
    // RunProfileChecks pins the two constants together and CheckPayoutBounds enforces the scaled rows against the cap it
    // is given).
    public const int MaximumRowAmount = 10000000;

    // What a run that defeated this many bosses is paid before tier scaling. A mode with more rounds than the table
    // has rows is incomplete shipped data: it fails loudly rather than paying a clamped row.
    public void Pay(int bossesDefeated, out int gold, out int dust, out int packs)
    {
        if (bossesDefeated < 0 || bossesDefeated >= rows.Length)
            throw new InvalidOperationException("No run reward row for " + bossesDefeated + " defeated bosses.");
        int[] row = rows[bossesDefeated];
        gold = row[0]; dust = row[1]; packs = row[2];
    }

    public (int Hero, int Pet) FightXp(int round, RunFightResult result, bool conceded = false)
    {
        if (round < 1 || round > fightXp.Length)
            throw new InvalidOperationException("No run XP row for boss round " + round + ".");
        if (conceded || (result == RunFightResult.Interrupted || result == RunFightResult.Escaped)) return (0, 0);
        var win = fightXp[round - 1];
        return result == RunFightResult.Won ? win
            : (GrindTiers.Scale(win.Hero, 0.5), GrindTiers.Scale(win.Pet, 0.5));
    }

    // No row, paid under any pace a save can carry, may exceed the receipt amount cap: a receipt paid over it could never
    // load back (LocalProfile's validation). Run when the table loads (RunCatalog in the plugin; the suites' table checks),
    // so a retuned table that could pay an unloadable receipt refuses to load instead.
    public void CheckPayoutBounds(IReadOnlyList<GrindTier> paces, int amountCap)
    {
        if (paces == null) throw new ArgumentNullException(nameof(paces));
        if (amountCap < 0) throw new ArgumentOutOfRangeException(nameof(amountCap));
        foreach (GrindTier pace in paces)
            for (int bosses = 0; bosses < rows.Length; bosses++)
                if (pace.Gold(rows[bosses][0]) > amountCap || pace.Dust(rows[bosses][1]) > amountCap)
                    throw new InvalidDataException("Run reward row " + bosses + " pays over the receipt cap " + amountCap
                        + " at the " + pace.Id + " pace (" + pace.Gold(rows[bosses][0]) + " gold).");
    }

    // Every round a shipped mode plays has a row (round 0, a boss-less run, included). Checked where both are known:
    // RunCatalog at load in the plugin, the suites' table checks. Pay stays the loud last line mid-run.
    public void CheckCoverage(int shippedRounds)
    {
        if (shippedRounds < 0 || shippedRounds > MaxBosses)
            throw new InvalidDataException("The run reward table covers rounds 0.." + MaxBosses + ", not " + shippedRounds + ".");
        if (shippedRounds > fightXp.Length)
            throw new InvalidDataException("The run XP table covers rounds 1.." + fightXp.Length + ", not " + shippedRounds + ".");
    }

    // Plugin path: the embedded table. MiniJSON is compiled into every host of this file (the client library in the
    // plugin, tests/shared in the suites), so the parser can default to it where none was installed.
    private static RunRewardTable FromResource(string name)
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = text => Json.Deserialize(text);
        using (Stream stream = typeof(RunRewardTable).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Missing run reward table resource: " + name))
        using (var reader = new StreamReader(stream))
            return Parse(reader.ReadToEnd());
    }

    // Strict parse (NpcWorldJson must be installed: plugin EmbeddedJson, test MiniJSON). Rows are numbered by bosses
    // defeated from 0 in order; row 0 must pay nothing (the anti-farming rule); amounts are bounded and non-negative.
    public static RunRewardTable Parse(string text)
    {
        var root = NpcWorldJson.Object(NpcWorldJson.Parse(text));
        int version = NpcWorldJson.Integer(root, "version");
        if (version != 1) throw new InvalidDataException("Unknown run reward table version: " + version);
        var parsed = new List<int[]>();
        foreach (object item in NpcWorldJson.List(root, "rewards"))
        {
            var row = NpcWorldJson.Object(item);
            int bosses = NpcWorldJson.Integer(row, "bosses");
            if (bosses != parsed.Count)
                throw new InvalidDataException("Run reward rows must be numbered 0, 1, 2... in order; got " + bosses + ".");
            int gold = NpcWorldJson.Integer(row, "gold"), dust = NpcWorldJson.Integer(row, "dust"),
                packs = NpcWorldJson.Integer(row, "packs");
            if (gold < 0 || gold > MaximumRowAmount || dust < 0 || dust > MaximumRowAmount || packs < 0 || packs > 16)
                throw new InvalidDataException("Run reward row " + bosses + " is out of bounds.");
            if (bosses == 0 && (gold != 0 || dust != 0 || packs != 0))
                throw new InvalidDataException("A run that defeated no boss pays nothing (row 0 must be zero).");
            parsed.Add(new[] { gold, dust, packs });
        }
        if (parsed.Count < 2) throw new InvalidDataException("A run reward table needs a zero row and at least one paying row.");

        var xp = new List<(int Hero, int Pet)>();
        var previous = (Hero: 0, Pet: 0);
        foreach (object item in NpcWorldJson.List(root, "fightXp"))
        {
            var row = NpcWorldJson.Object(item);
            int round = NpcWorldJson.Integer(row, "round");
            if (round != xp.Count + 1)
                throw new InvalidDataException("Run XP rows must be numbered 1, 2, 3... in order; got " + round + ".");
            var award = (Hero: NpcWorldJson.Integer(row, "heroXp"), Pet: NpcWorldJson.Integer(row, "petXp"));
            if (award.Hero <= previous.Hero || award.Pet <= previous.Pet || award.Hero > MaximumRowAmount || award.Pet > MaximumRowAmount)
                throw new InvalidDataException("Run XP must increase within bounds at round " + round + ".");
            xp.Add(award);
            previous = award;
        }
        if (xp.Count == 0) throw new InvalidDataException("The run XP table needs at least one boss round.");
        return new RunRewardTable(version, parsed.ToArray(), xp.ToArray());
    }
}
