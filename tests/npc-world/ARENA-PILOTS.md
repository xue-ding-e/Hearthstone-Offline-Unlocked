# Measuring Arena opponents

Run from the repository root with .NET 10 and Python 3.10 or later. The optional benchmark
uses the Arena matchmaker, reply prior, automatic deck plans, skill-aware mulligans, decorated
GoldenPilot and BotDriver fair views. It drives node-budget decisions synchronously without
a Unity frame deadline. It does not measure live UI timing. Keep outputs outside the repository.

```sh
dotnet build tests/npc-world -c Release
npc=tests/npc-world/bin/Release/net10.0/NpcWorldTests.dll
out=$(mktemp -d)
for mode in base pair play both; do
    dotnet "$npc" --arena-pilots 0 300 "$out/$mode" "$mode"
done
python tests/npc-world/arena_pilots.py "$out/base" "$out/both"
```

The two integers are the first seed and number of pairs. Split a long run across processes
with disjoint ranges and unique output prefixes such as base0 and base1. Compare runs on
the same machine with the same concurrency. The report reads all shards matching each prefix.
Use a fresh directory for each experiment. Compare base against pair and play separately
to distinguish the two effects.

- **base** disables Arena pairing and tie breaks as in #521.
- **pair** changes the identity distribution within the drawn rating band, skill and notable status.
  The original identity still seeds skill mistakes. Existing personality-specific
  evaluation weights can change with the selected NPC.
- **play** keeps the original identities and enables close-play preferences.
- **both** enables both changes. Only the subject changes in all comparisons.

The sample rotates through Easy, Medium and Hard, alternating Regular (0–4 wins, 0–1 losses)
and Underground (0–11 wins, 0–2 losses with redrafts enabled) at ratings 1050, 1250 and 1450.
It samples individual records without earlier opponent exclusions. Classic retains the unstyled
queue and is covered separately in ArenaSuite. Modern games enable Corpses and apply deck-specific
first-player rules after the seat swap.
Each seed plays twice with seats swapped. The opposing pilot always uses the unstyled
queue. The report scores ties as half a win and resamples paired seed differences.
The final 30% of sorted seeds are reported separately. Freeze seed ranges before tuning.
Keep the PR in draft if the paired 95% interval extends outside ±3 percentage points.

The games file records wins from the subject's perspective and whether the opening
keep set differed from the same skill policy without style. The moves file includes
decision time, action and target, choice IDs, driver and search fallbacks, original score, distinct first actions within
three points on completed safe lines, hand-size spread, style, first planner preference change, score
loss and skill guard. A planner change can be superseded by a skill mistake or validation.
A game with a fallback is still included in the strength estimate. Check its trace separately
before attributing any change to personality. Compare action traces with both controls disabled to
check replay stability.

The style rows count **games**, once per metric. A close choice requires at least two
distinct first actions within the three-point safety window on a comparable search.
A planner change counts any different preferred line, including a change later
in a turn. A tied action is a changed action with zero raw evaluation loss.
A changed action requires the first changed planner line to start differently and the
driver to submit that preferred first action without falling back. This conservative
count excludes changes later in a line, equal-score Discover ties and further replans.
For a paired recognition check sample one changed move per seed, randomize
the original and preferred columns and show the target style. Hide the answer key
until after scoring. Report abstentions and the sample size. Identical action
descriptions can occur for different copies or positions.

For schedule analysis use the [Arena catalog benchmark](../progression/ARENA-BALANCE.md).
The optional final argument `base` disables pairing. Run with the same catalog and 10,000
runs per difficulty in both modes. Compare level, run, record, deck ID, bucket and match
seed row by row. Group by difficulty and run to check repeats. For each deck trait
calculate the median over distinct deck IDs in each quality bucket. Compare the share
strictly above that median for each corresponding style across the two runs.

Tempo uses cheap minions, Control uses the late-to-early curve balance, Tribal uses
the largest minion tribe, Discover uses card text and Brewer uses the catalog's package
synergy score. These are proxies. A high score alone does not demonstrate a viable combo.
Only the supplied NPC deck is inspected. No new drafts or player data are required.
