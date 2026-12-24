using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class ChoiceReplayProof
{
    // Fingerprints from the engine immediately before 7eb5cb60, including both Assemble decisions.
    internal static void Run()
    {
        Check("TRL_343", "b4dd56240cd875fa1c745595d02847d1484096bd23991f6b4401dc2f7c9d0cc7");
        Check("BE_257", "f6f4929cab4826622b81f8e40df98a4cc697e0b939ecc5ee35916b0e7c7f8649");
    }

    private static void Check(string cardId, string expected)
    {
        const string pool = "b3ece3d8dca78428bd52bf3e4e76be44c506524faab295b84a99a64cc374b830";
        var manifest = PoolSnapshots.ForReplay(pool);
        var deck = new DeckSpec("fixture", "HERO_08", "Opponent", Enumerable.Repeat("CS2_182", 30).ToArray());
        var record = new GameRecord { Player = deck.Id, Opponent = deck.Id, Seed = 41,
            ReplaySchema = 3, PoolPolicyVersion = manifest.PolicyVersion, PoolManifestHash = pool };
        var game = Simulation.Create(record, replay: true, pools: manifest, playerDeck: deck, opponentDeck: deck);
        foreach (var side in new[] { game.Player2, game.Player1 })
            Simulation.Process(game, ChooseTask.Mulligan(side, new List<int>()));
        var player = game.CurrentPlayer;
        player.BaseMana = 10;
        var source = Generic.DrawCard(player, Cards.FromId(cardId));
        int step = 0;
        do
        {
            var legal = Simulation.Legal(game);
            string legalHash = Canonical.Sha(Canonical.Value(legal.Select(Simulation.TaskKey).ToArray()));
            Canonical.CaptureDecision(game, step++, player, player.Options(), legalHash);
            var pick = player.Choice != null ? legal.OfType<ChooseTask>().First()
                : legal.First(task => task.Source == source && (cardId != "TRL_343" || task.ChooseOne == 2));
            if (!Simulation.Process(game, pick)) throw new Exception("Rejected replay action for " + cardId);
        } while (player.Choice != null);
        string hash = Canonical.Sha(Canonical.State(game) + Canonical.DecisionTrace(game));
        if (step != (cardId == "TRL_343" ? 1 : 3) || hash != expected)
            throw new Exception($"{cardId} legacy state/legal/decision fingerprint {hash} after {step} inputs");
    }
}
