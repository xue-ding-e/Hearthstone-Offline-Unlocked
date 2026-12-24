using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class InformantHeldFormProof
{
    internal static void Unpinned_Informant(Game g, Controller p, string id)
    {
        // Literal xoroshiro fixtures catch fixed cycling, wrong candidate order and shared copy state.
        var expected = g.Seed switch {
            1 => new[] { CardClass.HUNTER, CardClass.WARRIOR, CardClass.DEATHKNIGHT, CardClass.MAGE },
            2 => new[] { CardClass.HUNTER, CardClass.SHAMAN, CardClass.SHAMAN, CardClass.WARLOCK },
            3 => new[] { CardClass.WARLOCK, CardClass.DEATHKNIGHT, CardClass.SHAMAN, CardClass.MAGE },
            _ => throw new ArgumentException("Informant proof requires seed 1..3")
        };
        g.SetRandomSeed(g.Seed);
        var rng = g.Random.Clone();
        var held = Add(p, id); int selected = held[GameTag.TAG_SCRIPT_DATA_NUM_1];
        Core2026Proof.Check(selected == 0 && g.Random.DrawCount == 0 && g.Random.CaptureState().Equals(rng.CaptureState()),
            "Unpinned_InformantEntryTurn: the turn it enters hand is the printed your-class state with zero draws (#520)");
        {
            // The reported bug: played on the turn it entered hand, it Discovers the holder's own class.
            var entry = g.CloneExact(history: true);
            PlayEntity(entry, entry.Player1, entry.IdEntityDic[held.Id]);
            var entryChoice = entry.Player1.Choice;
            Core2026Proof.Check(entryChoice != null && entryChoice.Choices.Count == 3 &&
                entryChoice.Choices.All(i => entry.IdEntityDic[i].Card.Class == CardClass.ROGUE && entry.IdEntityDic[i].Card.Type == CardType.SPELL),
                "Unpinned_InformantEntryTurn: entry-turn Battlecry offers three spells of the holder's class");
            PlayerDecisionProof.Answer(entry, entryChoice.Choices[0]);
        }
        var copy = Generic.Copy(p, p.Hero, held, Zone.HAND);
        Core2026Proof.Check(copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && g.Random.DrawCount == 0 && g.Random.CaptureState().Equals(rng.CaptureState()),
            "Unpinned_InformantCopyState: direct copy inherits the unset your-class state with zero draws");
        End(g);
        Core2026Proof.Check(held[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 &&
            g.Random.CaptureState().Equals(rng.CaptureState()), "assumed opponent start consumes no class RNG");
        foreach (var next in new[] { g, g.CloneExact(history: true), Game.LoadSnapshot(g.SaveSnapshot()) })
        {
            var expectedRng = rng.Clone();
            for (int turn = 0; turn < 2; turn++)
            {
                // Every swap excludes the current effective class (the holder's class on the first swap, then the last rolled class).
                expectedRng.Next(10); expectedRng.Next(10);
                End(next);
                Core2026Proof.Check(turn > 0 || (next.IdEntityDic[held.Id][GameTag.TAG_SCRIPT_DATA_NUM_1] != (int)p.HeroClass
                    && next.IdEntityDic[copy.Id][GameTag.TAG_SCRIPT_DATA_NUM_1] != (int)p.HeroClass),
                    "Unpinned_InformantFirstSwap: first turn start always swaps away from the holder's class");
                Core2026Proof.Check(next.IdEntityDic[held.Id][GameTag.TAG_SCRIPT_DATA_NUM_1] == (int)expected[2 * turn] &&
                    next.IdEntityDic[copy.Id][GameTag.TAG_SCRIPT_DATA_NUM_1] == (int)expected[2 * turn + 1] &&
                    next.Random.DrawCount == 2 + 2 * turn && next.Random.CaptureState().Equals(expectedRng.CaptureState()),
                    "Unpinned_InformantClassChoice: exact independent seeded rerolls and two draws after clone/load, seed=" + g.Seed + ", turn=" + turn);
                if (turn == 0)
                {
                    End(next);
                    Core2026Proof.Check(next.Random.CaptureState().Equals(expectedRng.CaptureState()), "opponent start does not reroll either copy");
                }
            }
            var card = next.IdEntityDic[held.Id]; int cls = card[GameTag.TAG_SCRIPT_DATA_NUM_1];
            {
                // A copy made while a class is selected inherits it without rerolling (marker entry task must not reset).
                var before = next.Random.CaptureState();
                var lateCopy = Generic.Copy(next.Player1, next.Player1.Hero, card, Zone.HAND);
                Core2026Proof.Check(lateCopy[GameTag.TAG_SCRIPT_DATA_NUM_1] == cls && next.Random.CaptureState().Equals(before),
                    "Unpinned_InformantCopyState: a copy of a rolled Informant inherits the selected class with zero draws");
            }
            PlayEntity(next, next.Player1, card);
            var choice = next.Player1.Choice;
            Core2026Proof.Check(choice != null && choice.Choices.Count == 3 && choice.Choices.Select(i => next.IdEntityDic[i].Card.Id).Distinct().Count() == 3 &&
                choice.Choices.All(i => next.IdEntityDic[i].Card.Class != CardClass.NEUTRAL &&
                    CardClassRules.IsAllowedInDeck(next.IdEntityDic[i].Card, (CardClass)cls) && next.IdEntityDic[i].Card.Type == CardType.SPELL),
                "three distinct spells match selected class: " + cls + ", offers=" +
                (choice == null ? "none" : string.Join(",", choice.Choices.Select(i => next.IdEntityDic[i].Card.Id + ":" + next.IdEntityDic[i].Card.Class))));
            int chosen = choice.Choices[0];
            while (!next.Player1.HandZone.IsFull) Add(next.Player1, "CS2_182");
            PlayerDecisionProof.Answer(next, chosen);
            Core2026Proof.Check(next.Player1.Choice == null && next.Player1.HandZone.Count == 10 &&
                next.IdEntityDic[chosen].Zone != next.Player1.HandZone, "full-hand Discover burns overflow and settles without retry");
        }
    }
}
