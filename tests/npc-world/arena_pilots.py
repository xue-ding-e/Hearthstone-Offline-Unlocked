"""Paired, seat-swapped Arena pilot report. Arguments are two shard prefixes."""
from collections import Counter, defaultdict
import csv
import glob
import random
import statistics
import sys
from pathlib import Path

SCORE = {"WON": 1.0, "LOST": 0.0, "TIED": 0.5}


def load(prefix):
    games = {}
    counts = Counter()
    fallback_counts = Counter()
    driver = search = 0
    styles = defaultdict(set)
    opportunities, planned, acted, tied = set(), set(), set(), set()
    timings, changes, guards = [], 0, set()
    for filename in sorted(glob.glob(glob.escape(prefix) + "*.games")):
        with open(filename, encoding="utf-8-sig", newline="") as stream:
            for row in csv.DictReader(stream, delimiter="\t"):
                key = int(row["seed"]), int(row["seat"])
                if key in games or key[1] not in (0, 1) or row["result"] not in SCORE:
                    raise ValueError(f"Duplicate or invalid row {key} in {filename}")
                games[key] = row
        with Path(filename).with_suffix(".moves").open(encoding="utf-8-sig", newline="") as stream:
            for row in csv.DictReader(stream, delimiter="\t"):
                key = int(row["seed"]), int(row["seat"])
                if key not in games:
                    raise ValueError(f"Unfinished game {key} in {filename}")
                counts[key] += 1
                driver += bool(row["fallback"])
                search += bool(row["searchFallback"])
                fallback_counts[key] += bool(row["fallback"] or row["searchFallback"])
                if row["player"] == row["seat"]:
                    if "acted" in row:
                        styles[row["style"] or "Neutral"].add(key)
                        if row["opportunity"] == "True":
                            opportunities.add(key)
                        if row["changed"] == "True":
                            planned.add(key)
                        if row["acted"] == "True":
                            if float(row["loss"]) == 0:
                                tied.add(key)
                            acted.add(key)
                    timings.append(float(row["ms"]))
                    changes += row.get("changed") == "True"
                    if row.get("guard"):
                        guards.add(key)
    if not games or any((s, 1 - i) not in games for s, i in games):
        raise ValueError(f"Expected complete seat pairs under {prefix}")
    if any(counts[key] != int(game["moves"]) for key, game in games.items()):
        raise ValueError(f"Incomplete decision traces under {prefix}")
    if any(fallback_counts[key] != int(game["fallbacks"]) for key, game in games.items()):
        raise ValueError(f"Fallback totals disagree with traces under {prefix}")
    fallbacks = sum(int(r["fallbacks"]) for r in games.values())
    p95 = statistics.quantiles(timings, n=20)[18]
    print(f"{prefix} games={len(games)} fallbacks (both seats)={fallbacks} driver={driver} search={search} "
          f"subject guarded games={len(guards)} planner changes={changes}/{len(timings)} p95={p95:.1f}ms")
    opening = {key for key, game in games.items() if game.get("openingChanged") == "True"}
    for style, keys in sorted(styles.items()):
        print(f"  {style} games={len(keys)} close choices={len(keys & opportunities)} "
              f"planner changed={len(keys & planned)} ({len(keys & planned) / len(keys):.1%}) "
              f"tied action={len(keys & tied)} "
              f"opening changed={len(keys & opening)} changed action={len(keys & acted)} "
              f"either={len(keys & (opening | acted)) / len(keys):.1%}")
    return games


def compare(base, candidate):
    if base.keys() != candidate.keys():
        raise ValueError("Mismatched seeds")
    for key in base:
        if any(base[key][k] != candidate[key][k] for k in ("deck", "control", "level", "wins", "skill", "queue", "losses", "rating")):
            raise ValueError(f"Matchup mismatch at {key}")

    def score(games, seed):
        return 50 * sum(SCORE[games[seed, i]["result"]] for i in (0, 1))

    seeds = sorted({s for s, _ in base})
    split = 7 * len(seeds) // 10
    for name, group in (("overall", seeds), ("development", seeds[:split]), ("holdout", seeds[split:])):
        if not group:
            continue
        rng = random.Random(521)
        a = [score(base, s) for s in group]
        b = [score(candidate, s) for s in group]
        delta = [y - x for x, y in zip(a, b)]
        boot = sorted(statistics.mean(rng.choices(delta, k=len(group))) for _ in range(10000))
        print(f"{name} pairs={len(group)} base={statistics.mean(a):.2f}% "
              f"candidate={statistics.mean(b):.2f}% delta={statistics.mean(delta):+.2f}pp "
              f"95% CI [{boot[249]:+.2f}, {boot[9749]:+.2f}]pp")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit("Usage: arena_pilots.py BASE_PREFIX CANDIDATE_PREFIX")
    compare(load(sys.argv[1]), load(sys.argv[2]))
