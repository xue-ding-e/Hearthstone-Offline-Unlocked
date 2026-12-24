using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineSpell = SabberStoneCore.Model.Entities.Spell;

internal static partial class Program
{
    // #506: Dragon's Fury's cast must reveal the selected spell on the native wire (REVEAL_CARD block with SHOW then
    // HIDE, Spire Security's shape) from both seats, keep the spell in the deck, keep the other deck card hidden, deal
    // its Cost to all minions, and keep R7 admission for the play.
    [GroupProof("dragons-fury-native", ProofKind.Native)]
    private static void DragonsFuryHistory()
    {
        foreach (bool npcSeat in new[] { false, true })
        foreach (bool multipleSpells in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: npcSeat, deck: "mage");
            if (npcSeat)
                // ActNpc reads the profile's personality (starter mage deck resolves none), so lend it a catalog profile.
                typeof(NativeMatch).GetField("npcProfile", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(match, NpcCatalog.All[0]);
            var game = match.Game;
            var owner = game.CurrentPlayer;
            foreach (var held in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(held));
            foreach (var card in owner.DeckZone.ToArray()) owner.SetasideZone.Add(owner.DeckZone.Remove(card));
            var spell = (EngineSpell)EngineEntity.FromCard(owner, Cards.FromId("CS2_029"));   // Fireball, Cost 4
            owner.DeckZone.Add(spell);
            if (multipleSpells) EngineEntity.FromCard(owner, Cards.FromId("CS2_023"), zone: owner.DeckZone);
            var stowaway = EngineEntity.FromCard(owner, Cards.FromId("CS2_182"));       // never a spell: stays hidden
            owner.DeckZone.Add(stowaway);
            var fury = EngineEntity.FromCard(owner, Cards.FromId("LOOT_172"), zone: owner.HandZone);
            // Fresh undamaged victims on both boards pin the exact per-hit AoE amount.
            var own = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_200"), zone: owner.BoardZone);
            var foe = (Minion)EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_200"), zone: owner.Opponent.BoardZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            if (npcSeat)
            {
                var task = owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == fury.Id);
                match.ActNpc(new GoldenDecision(BotAction.From(task), 0, 1, 1, "Exhausted", null, null));
            }
            else SendBoardTransportOption(match, capture, fury, 0);
            var packets = capture.HistorySnapshots(cursor).ToList();
            var rows = packets.SelectMany(packet => packet.List).ToList();
            string seat = (npcSeat ? "NPC seat" : "human seat") + (multipleSpells ? ", two spells" : ", one spell");
            int revealStart = rows.FindIndex(row => row.HasPowerStart && row.PowerStart.Type == (HistoryBlock.Type)(int)BlockType.REVEAL_CARD);
            Check(revealStart >= 0 && rows[revealStart].PowerStart.Source == fury.Id,
                seat + ": the cast opens a REVEAL_CARD block sourced by Dragon's Fury");
            int revealEnd = rows.FindIndex(revealStart + 1, row => row.HasPowerEnd);
            Check(revealEnd > revealStart, seat + ": the reveal block closes");
            var body = rows.Skip(revealStart + 1).Take(revealEnd - revealStart - 1).ToList();
            var shown = body.Single(row => row.HasShowEntity).ShowEntity;
            var selected = game.IdEntityDic[shown.Entity] as EngineSpell;
            Check(selected != null && selected.Card.Id == shown.Name && (multipleSpells || selected == spell),
                seat + ": the selected spell's identity is shown inside the reveal block");
            Check(body.Any(row => row.HasHideEntity && row.HideEntity.Entity == selected.Id),
                seat + ": the spell is hidden again inside the reveal block");
            var otherCards = owner.DeckZone.Where(card => card != selected).Select(card => card.Id).Append(stowaway.Id).ToHashSet();
            Check(!rows.Any(row => row.HasShowEntity && otherCards.Contains(row.ShowEntity.Entity))
                && !rows.Any(row => row.HasFullEntity && otherCards.Contains(row.FullEntity.Entity) && row.FullEntity.Name.Length > 0),
                seat + ": the other deck card stays hidden");
            Check(!rows.Any(row => row.HasTagChange && row.TagChange.Entity == selected.Id && row.TagChange.Tag == (int)GameTag.ZONE),
                seat + ": the revealed spell never changes zone");
            Check(selected.Zone == owner.DeckZone, seat + ": the spell is still in the deck after the cast");
            Check(own.Damage == selected.Cost && foe.Damage == selected.Cost,
                seat + ": the AoE damage on both boards equals the revealed spell's Cost");
            // Admission judges targets against the full received state, so include the game's own packets from the start.
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(faults.Count == 0, seat + ": R7 admission holds for the Dragon's Fury play: " + string.Join("; ", faults));
            capture.SerializeAll();
            Console.WriteLine("PASS Dragon's Fury reveal (" + seat + "): REVEAL_CARD with SHOW/HIDE, spell kept in deck, cost-matched AoE, R7 holds");
        }
    }
}
