"""Summarize --arena-sample CSV using card facts independently of DraftBot."""
import csv
import json
import statistics
import sys
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def report(path, held_path=None, targets_path=None):
    held = []
    catalog = json.loads((ROOT / "data/npc/arena-decks-v1.json").read_text(encoding="utf8"))
    classes = {row["hero"]: row["class"] for row in catalog["decks"]}
    facts = json.loads((ROOT / "facts/violet-hold-2026-09.json").read_text(encoding="utf8"))
    cards = {c["id"]: c for c in facts["cards"] + facts["overlay"]["cards"]}
    tags = {key: dict(card["tags"]) for key, card in cards.items()}
    def elemental(t):
        return t.get(200) in (18, 26) or t.get(2540) == 1

    def beast_attacks(values):
        return Counter(t.get(47) for t in values if t.get(200) in (20, 26) or t.get(2542) == 1)

    # Conservative printed requirements. No credit for generated cards or stat buffs.
    def support(group, ids):
        values = [tags[key] for key in ids]
        if group == "CORE_OG_044":
            return sum(443 in t for t in values)
        if group == "TLC_836":
            return sum(t.get(48) == 1 and t.get(202) in (4, 5) for t in values)
        if group == "TLC_110":
            return sum(elemental(t) and t.get(202) == 4 for t in values)
        if group == "TLC_830":
            return len(set(beast_attacks(values)) & {1, 3, 5, 7})
        if group == "TLC_229":
            return len({t.get(200) for t in values} & {2, 11, 14, 15, 17, 18, 20, 21, 23, 24, 43, 92})
        if group == "TLC_426":
            return sum(t.get(200) == 14 for t in values)
        if group == "CAP_106":
            return sum("Cannoneer" in cards[key].get("text", "") for key in ids)
        if group in ("CATA_458", "CORE_EX1_012"):
            return sum(tags[key].get(202) == 5 and "$" in cards[key].get("text", "")
                       and "damage" in cards[key]["text"].lower() for key in ids)
        return None

    stats = defaultdict(list)
    coverage = Counter()
    with open(path, newline="", encoding="utf8") as source:
        for row in csv.DictReader(source):
            deck = row["picks"].split()
            offers = row["offers"].split()
            assert len(deck) == 30 and len(offers) == 78
            assert all(card in offers[3*i:3*i+3] for i, card in enumerate(deck[4:]))
            split = "holdout" if int(row["replicate"]) >= 70 else "train"
            group = row["group"]
            key = split, row["policy"]
            early = sum(tags[c].get(48, 0) <= 2 and tags[c].get(202) == 4 for c in deck)
            stats[key + ("all",)].append((early, int(max(Counter(deck).values()) >= 3)))
            if row["policy"] == "bot" and group == "TLC_110":
                coverage["Esho compatible"] += all(tags[k].get(202) != 4 or elemental(tags[k]) for k in deck[1:])
            if row["policy"] == "bot" and group == "TLC_830":
                counts = beast_attacks(tags[k] for k in deck[1:])
                minimum = min(counts[a] for a in (1, 3, 5, 7))
                coverage["Beast all four"] += minimum >= 1
                coverage["Beast two each"] += minimum >= 2
            picked = support(group, deck[4:])
            if picked is not None:
                stats[key + (group,)].append((support(group, offers), picked, int(picked == 0)))
                if split == "holdout" and row["policy"] == "bot":
                    held.append({
                        "id": group + "-" + row["replicate"], "legendaryGroup": group,
                        "class": classes[row["hero"]],
                        "cards": [{"id": card, "count": n} for card, n in sorted(Counter(deck).items())],
                    })
    if held_path:
        # Keep the original eight groups paired with the same opponents when adding Esho.
        held.sort(key=lambda row: row["legendaryGroup"] == "TLC_110")
        Path(held_path).write_text(json.dumps({"decks": held}), encoding="utf8")
    if targets_path:
        targets = [row for row in held if row["legendaryGroup"] in ("TLC_110", "TLC_830")]
        Path(targets_path).write_text(json.dumps({"decks": targets}), encoding="utf8")
    print("Complete bot decks across all replicates", dict(coverage))
    print("split policy group n offered picked zero_rate (all rows show early minions and 3+ copy rate)")
    for key, rows in sorted(stats.items()):
        print(*key, len(rows), *(round(statistics.mean(col), 4) for col in zip(*rows)))


if __name__ == "__main__":
    report(*sys.argv[1:])
