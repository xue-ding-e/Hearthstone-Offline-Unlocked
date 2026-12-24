using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Tasks.PlayerTasks;

internal enum ArenaStyle { Neutral, Tempo, Control, Tribal, Discover, Brewer }

// Immutable, encounter-local hints. Only root hand and public action IDs are consulted.
internal sealed class ArenaPlay
{
    internal ArenaStyle Style { get; }
    private readonly HashSet<string> favored, payoffs, draws;
    private readonly Func<string, double> offer;

    internal ArenaPlay(ArenaStyle style, IEnumerable<string> cards, IEnumerable<string> rewards = null,
        Func<string, double> offer = null, IEnumerable<string> drawCards = null)
    {
        Style = style;
        favored = new HashSet<string>(cards, StringComparer.Ordinal);
        payoffs = new HashSet<string>((rewards ?? Array.Empty<string>()).Where(id => !QuestValue.IsQuest(id)), StringComparer.Ordinal);
        draws = new HashSet<string>(drawCards ?? Array.Empty<string>(), StringComparer.Ordinal);
        this.offer = offer;
    }

    internal double DiscoverBonus(string id, string source) =>
        offer != null && favored.Contains(source) ? offer(id) : 0;

    internal ArenaStyle Secondary { get; private set; }

    internal ArenaPlay WithSecondary(ArenaStyle secondary)
    {
        if (secondary == Style || secondary == ArenaStyle.Neutral) return this;
        var copy = (ArenaPlay)MemberwiseClone();
        copy.Secondary = secondary;
        return copy;
    }

    // Only inspect cached line summaries, root hand and public action IDs.
    // The strongest grade requires an actual setup followed by its payoff.
    private double Bonus(TurnLine line, FairFacts facts)
    {
        int face = 0, trades = 0, spent = 0;
        bool setup = facts.Own.Board.Any(c => favored.Contains(c.CardId));
        bool supported = false, synergy = false;
        foreach (var action in line.Actions)
        {
            if (TurnLine.IsAttack(action))
            {
                if (action.Target == facts.Opponent.Hero.EntityId) face++;
                else if (facts.Opponent.Board.Any(c => c.EntityId == action.Target && c.Attack > 0)) trades++;
            }
            if (action.Type != PlayerTaskType.PLAY_CARD) continue;
            var card = facts.Own.Hand.FirstOrDefault(c => c.EntityId == action.Source);
            if (card == null) continue;
            spent += Math.Max(0, card.Cost);
            if (setup && payoffs.Contains(card.CardId)) synergy = true;
            if (favored.Contains(card.CardId)) { setup = true; supported = true; }
        }
        if (synergy) return 3;
        bool develop = line.BoardCount > facts.Own.Board.Count;
        bool reserve = line.HandIds.Length >= facts.Own.Hand.Count && line.BoardCount <= 3;
        bool tempo = face > 0 || develop && spent >= facts.Own.Mana;
        bool control = trades > 0 || reserve && face == 0;
        if (supported || Style == ArenaStyle.Tempo && tempo || Style == ArenaStyle.Control && control) return 1.5;
        if (Style == ArenaStyle.Tempo && develop || Style == ArenaStyle.Control && reserve ||
            Secondary == ArenaStyle.Tempo && tempo || Secondary == ArenaStyle.Control && control) return .5;
        return 0;
    }

    // A style may keep one additional playable card. It cannot discard a quest, an
    // existing curve keep or a prerequisite, or replace the skill's greedy roll.
    internal IReadOnlyList<int> Opening(MulliganView view, DeckPlan plan, List<int> kept)
    {
        var held = view.Offered.Where(c => kept.Contains(c.EntityId)).ToArray();
        bool early = held.Any(c => c.Cost >= 1 && c.Cost <= 2);
        bool pressure = plan.MatchupClasses.Any(m => m.Matchup == Matchup.Aggro && m.Classes.Contains(view.OpponentClass));
        bool Candidate(MulliganCard card)
        {
            if (card.CardId == "GAME_005" || kept.Contains(card.EntityId) || card.Cost > (early ? 3 : 2) ||
                QuestValue.IsQuest(card.CardId)) return false;
            bool Has(CardRole role) => plan.CardRoles.Any(r => r.CardId == card.CardId && (r.Roles & role) != 0);
            switch (Style)
            {
                case ArenaStyle.Tempo: return card.Cost <= 2 && Has(CardRole.Development | CardRole.Rush);
                case ArenaStyle.Control: return pressure && Has(CardRole.Removal | CardRole.Rush);
                case ArenaStyle.Discover: return favored.Contains(card.CardId);
                case ArenaStyle.Tribal:
                case ArenaStyle.Brewer:
                    return early && (favored.Contains(card.CardId) ||
                        payoffs.Contains(card.CardId) && held.Any(c => favored.Contains(c.CardId)));
                default: return false;
            }
        }
        var extra = view.Offered.Where(Candidate).OrderBy(c => c.Cost).ThenBy(c => c.EntityId).FirstOrDefault();
        if (extra != null) kept.Add(extra.EntityId);
        return view.Offered.Where(c => kept.Contains(c.EntityId)).Select(c => c.EntityId).ToArray();
    }

    internal static bool Eligible(TurnLine line) => line != null && line.Completed && line.PublicBoardSafe &&
        !line.Survival.HasValue && !line.UnverifiedWin && !line.UncertifiedEndTurnWin && Math.Abs(line.Value) < 999000 &&
        line.Actions.Count > 0 && line.Actions[0].Type != PlayerTaskType.END_TURN;

    // Prefer a recognizable opener only when the scored lines and their style
    // bonuses tie. Use actions the search actually evaluated, never reorder a line.
    private int Lead(BotAction action, FairFacts facts)
    {
        bool attack = TurnLine.IsAttack(action);
        bool face = attack && action.Target == facts.Opponent.Hero.EntityId;
        if (Style == ArenaStyle.Tempo) return face ? 2 : action.Type == PlayerTaskType.PLAY_CARD ? 1 : 0;
        if (Style == ArenaStyle.Control)
        {
            var threat = attack ? facts.Opponent.Board.FirstOrDefault(c => c.EntityId == action.Target) : null;
            return threat == null ? 0 : 1 + Math.Max(0, threat.Attack);
        }
        if (attack)
        {
            var minion = facts.Own.Board.FirstOrDefault(c => c.EntityId == action.Source);
            if (minion == null) return 0;
            // Lead the charge with the tribe. Brewers test the waters with
            // small attacks. Discover pilots favor trades that save a card.
            if (Style == ArenaStyle.Tribal) return favored.Contains(minion.CardId) ? 2 : 0;
            if (Style == ArenaStyle.Brewer) return minion.Attack <= 2 ? 1 : 0;
            if (Style == ArenaStyle.Discover && !face)
                return facts.Opponent.Board.Any(c => c.EntityId == action.Target &&
                    c.Health <= minion.Attack && c.Attack < minion.Health && !c.DivineShield) ? 1 : 0;
            return 0;
        }
        if (action.Type != PlayerTaskType.PLAY_CARD) return 0;
        var card = facts.Own.Hand.FirstOrDefault(c => c.EntityId == action.Source);
        if (card == null) return 0;
        // Quests need to be active before their triggers, even on equal-score lines.
        if ((Style == ArenaStyle.Tribal || Style == ArenaStyle.Brewer) && QuestValue.IsQuest(card.CardId)) return 5;
        if (favored.Contains(card.CardId)) return 4;
        if (payoffs.Contains(card.CardId)) return 3;
        // Brewers lead with cheap enablers. Discover pilots collect information
        // before committing attacks or playing the rest of their hand.
        if (Style == ArenaStyle.Brewer && card.Cost <= 2) return 2;
        if (Style == ArenaStyle.Discover && draws.Contains(card.CardId)) return 2;
        return 0;
    }

    internal TurnLine Pick(TurnLine best, List<TurnLine> lines, FairFacts facts)
    {
        if (Style == ArenaStyle.Neutral || !Eligible(best)) return best;
        var chosen = best;
        double high = best.Value + Bonus(best, facts);
        foreach (var line in lines)
        {
            if (line == best || !Eligible(line) || line.Value < best.Value - 3) continue;
            double value = line.Value + Bonus(line, facts);
            if (value > high || value == high && (line.Value > chosen.Value ||
                line.Value == chosen.Value && Lead(line.Actions[0], facts) > Lead(chosen.Actions[0], facts)))
            {
                high = value;
                chosen = line;
            }
        }
        // Never turn a validated pass into a play, or choose a line worse than passing.
        if (chosen != best && lines.Any(l => l.Actions.Count == 0 && l.Value >= chosen.Value)) return best;
        return chosen;
    }
}
