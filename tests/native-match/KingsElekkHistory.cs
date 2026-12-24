using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    // #360: King's Elekk's Joust reveals one minion from each deck. The client's joust UI reads the JOUST MetaData Info and
    // shows those entities, so every wire Info id must be a minion whose identity was just shown, with and without a doubled
    // Battlecry (Battle Totem), and an empty minion pool on one side must reveal nothing for that side.
    [GroupProof("kings-elekk-native", ProofKind.Native)]
    private static void KingsElekkHistory()
    {
        foreach (bool doubled in new[] { false, true })
        foreach (bool emptyOpponentMinions in new[] { false, true })
        {
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "mage", "mage", 8427) {
                Encounter = new EncounterSpec { FirstPlayer = 1, PlayerLoadout = doubled ? new[] { "LOOTA_846" } : null }
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var game = match.Game;
            var owner = game.Player1;
            foreach (var held in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(held));
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            Check(owner.ExtraBattlecry == doubled, "Battle Totem activates through the encounter loadout");
            // Both decks hold a spell beside the minions: a spell must never be revealed or named by the Joust.
            var myMinion = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_182"));   // Yeti, Cost 4
            var mySpell = EngineEntity.FromCard(owner, Cards.FromId("CS2_032"));            // Flamestrike
            SetDeck(owner, new[] { mySpell, myMinion });
            var foe = owner.Opponent;
            var foeMinion = (Minion)EngineEntity.FromCard(foe, Cards.FromId("CS2_121"));    // Cleric, Cost 1
            var foeSpell = EngineEntity.FromCard(foe, Cards.FromId("CS2_029"));
            SetDeck(foe, emptyOpponentMinions ? new[] { foeSpell } : new[] { foeSpell, foeMinion });
            var elekk = EngineEntity.FromCard(owner, Cards.FromId("AT_058"), zone: owner.HandZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            SendBoardTransportOption(match, capture, elekk, 1);
            var rows = History(capture, cursor);
            string label = (doubled ? "doubled" : "single") + (emptyOpponentMinions ? ", opponent without minions" : "");
            var metas = rows.Where(row => row.HasMetaData && row.MetaData.Type == (HistoryMeta.Type)(int)MetaDataType.JOUST).ToList();
            Check(metas.Count == (doubled ? 2 : 1), label + ": exactly " + (doubled ? "two" : "one") + " JOUST MetaData rows, got " + metas.Count);
            Check(!rows.Any(row => row.HasFullEntity && (row.FullEntity.Entity == myMinion.Id || row.FullEntity.Entity == foeMinion.Id)),
                label + ": the reveal uses existing deck entities, with no duplicate FULL_ENTITY");
            for (int joust = 0; joust < metas.Count; joust++)
            {
                var meta = metas[joust];
                var expected = new List<IPlayable>();
                if (joust == 0) expected.Add(myMinion);
                if (!emptyOpponentMinions) expected.Add(foeMinion);
                Check(meta.MetaData.Info.SequenceEqual(expected.Select(card => card.Id)),
                    label + ": JOUST names the eligible minions from each deck");
                int at = rows.IndexOf(meta);
                int start = rows.FindLastIndex(at, row => row.HasPowerStart
                    && (int)row.PowerStart.Type == (int)BlockType.JOUST);
                int end = rows.FindIndex(at, row => row.HasPowerEnd);
                Check(start >= 0 && end > at, label + ": each reveal has its own closed JOUST block");
                foreach (var card in expected)
                    Check(rows.Skip(start + 1).Take(at - start - 1).Any(row => row.HasShowEntity
                            && row.ShowEntity.Entity == card.Id && row.ShowEntity.Name == card.Card.Id)
                        && rows.Skip(at + 1).Take(end - at - 1).Any(row => row.HasHideEntity && row.HideEntity.Entity == card.Id),
                        label + ": the JOUST block shows and hides each selected minion");
                Check(meta.MetaData.Data == (joust == 0 ? myMinion.Id : emptyOpponentMinions ? 0 : foeMinion.Id),
                    label + ": JOUST Data names the winning minion, or zero when neither side has one");
            }
            Check(!rows.Any(row => row.HasShowEntity && row.ShowEntity.Entity == mySpell.Id && row.ShowEntity.Name.Length > 0)
                && !rows.Any(row => row.HasShowEntity && row.ShowEntity.Entity == foeSpell.Id && row.ShowEntity.Name.Length > 0),
                label + ": no deck spell identity is ever revealed");
            Check(owner.HandZone.SequenceEqual(new IPlayable[] { myMinion }) && mySpell.Zone == owner.DeckZone
                && foeSpell.Zone == foe.DeckZone, label + ": draw the winning friendly minion once and keep both spells in their decks");
            // Admission judges targets against the full received state, so include the game's own packets from the start.
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(faults.Count == 0, label + ": R7 admission holds: " + string.Join("; ", faults));
            capture.SerializeAll();
            Console.WriteLine("PASS King's Elekk joust (" + label + "): minions only in JOUST Info, identities shown, spells hidden, R7 holds");
        }
    }

    private static void SetDeck(Controller owner, IPlayable[] cards)
    {
        foreach (var old in owner.DeckZone.ToArray()) owner.SetasideZone.Add(owner.DeckZone.Remove(old));
        foreach (var card in cards) owner.DeckZone.Add(card);
    }
}
