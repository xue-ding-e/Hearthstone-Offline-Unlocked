namespace TransportInvariants;

// Six stress-deck cases (seven immutable replays) from the pre-Black-Empire card pool, each the game that exposed one
// finding (details in meta-pre-be-shape-evidence.md). ice-barrier: a repeated cast installed an already-active
// Secret twice and crashed the game (the original 67 actions are kept, then extended to completion). TIME_876e: a
// held Shapeshifter's transform must not be read as a hand buff. CORE_BT_416, EDR_226, TIME_704: a held card becomes
// its Genn form and gets its old buff layer back, which is a restore, not a new buff. TLC_100t3: an exhausted
// location's Deathrattle arrives as its own block. A re-recorded replay must still pass its witness check below
// (TLC_100t3, TIME_876e).
internal static class MetaPreBeProof
{
    internal static bool Witnessed(HistoryShape shape) => shape.Findings.Any(f =>
        f.Rule == "SPLIT_EFFECT_BLOCK" && f.Card == "TLC_100t3"
        && f.Detail == "sibling-POWER under=PLAY header=differs meta=DAMAGE"
        && f.Conditions?.Contains(HistoryShapeCondition.ExhaustionDeathrattle) == true);

    internal static int Run(string only = null)
    {
        int failures = 0;
        foreach (string name in new[] { "ice-barrier", "TIME_876e", "CORE_BT_416", "EDR_226", "TIME_704", "TLC_100t3" })
        {
            if (only != null && name != only) continue;
            try
            {
                var source = File.ReadAllText($"tests/transport-invariants/replays/meta-pre-be/{name}.json");
                var replay = TransportReplay.Parse(source);
                var runner = new Runner();
                SelfChecks.Check(replay.PlayerDeck?.Cards.Length == 30 && replay.OpponentDeck?.Cards.Length == 30,
                    name + " retains original stress decks independently of registry growth");
                var shape = runner.Run(replay, verify: true);
                if (name == "TLC_100t3")
                {
                    // #574 replaced the original trace with a post-mulligan game that ends before the activation.
                    // Verify both games in full. The exact pre-#574 trace from 779b2d88 must still reach the witness.
                    SelfChecks.Check(runner.CardsPlayed.Contains("TLC_100") && replay.Game.Actions.Count == 93
                        && replay.Game.Turns == 24 && replay.Game.Winner == 2,
                        "the #574 trace plays Elise and keeps its complete result");
                    var prior = TransportReplay.Parse(File.ReadAllText(
                        "tests/transport-invariants/replays/meta-pre-be/TLC_100t3-pre574.json"));
                    SelfChecks.Check(prior.Game.LegacyMulliganOrder && !replay.Game.LegacyMulliganOrder &&
                        prior.Game.Id == replay.Game.Id && prior.Game.Seed == replay.Game.Seed &&
                        prior.PlayerDeck.Cards.SequenceEqual(replay.PlayerDeck.Cards) &&
                        prior.OpponentDeck.Cards.SequenceEqual(replay.OpponentDeck.Cards), "same stress decks and seed");
                    var original = new Runner();
                    var witness = original.Run(prior, verify: true);
                    SelfChecks.Check(prior.Game.Actions.Count == 113 && prior.Game.Turns == 26 && prior.Game.Winner == 2 &&
                        original.Failures == 0 && original.ViolationCount == 0, "pre-#574 replay remains exact");
                    SelfChecks.Check(Witnessed(witness), name + " retains the original exhaustion Deathrattle regression witness");
                    HistoryShapeProof.LocationExhaustion();
                }
                if (name == "TIME_876e")
                    // The original regression: a held Shapeshifter (entity 17) turns into TIME_858 at step 99 (a definition reset, not a buff),
                    // and the classifier must not call it a hand buff. A re-record that drops the transform cannot pass.
                    SelfChecks.Check(runner.ChangeLog.Any(c => c.Step == 99 && c.Entity == 17 && c.Card == "TIME_858")
                        && !shape.Findings.Any(f => f.Rule == "HAND_BUFF_FX"),
                        name + " retains the original Shapeshifter transform witness (CHANGE_ENTITY 17 to TIME_858 at step 99, no HAND_BUFF_FX)");
                SelfChecks.Check(runner.Failures == 0 && runner.ViolationCount == 0, name + " transport clean");
                Console.WriteLine("PASS meta-pre-be replay " + name);
            }
            catch (Exception error) { failures++; Console.Error.WriteLine("FAIL meta-pre-be " + name + ": " + error); }
        }
        bool shapes = HistoryShapeReport.Write(false);
        return failures != 0 ? 2 : shapes ? 0 : 1;
    }
}
