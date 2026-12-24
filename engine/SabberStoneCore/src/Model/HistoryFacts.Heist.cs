using System;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Model
{
    public enum HeistProgressKind { HeroAttack, WeaponEquipped, DivineShieldLost, HealthRestored, CardDrawn }

    // Amount-only evidence for Heist unlocks. These facts carry no private entity information.
    public sealed class HeistProgressFact : HistoryFact
    {
        public HeistProgressKind Kind { get; }
        public int Amount { get; }

        internal HeistProgressFact(long sequence, int turn, int controller, int active, HeistProgressKind kind, int amount)
            : base(sequence, turn, controller, active)
        {
            Kind = kind;
            Amount = amount;
        }

        internal override string Payload() => FormattableString.Invariant($"{(int)Kind},{Amount}");
    }

    public partial class Game
    {
        // Use the starting encounter, since either hero can change during play.
        internal bool IsHeistEncounter =>
            _gameConfig.Player2HeroCard?.Id.StartsWith("DALA_BOSS_", StringComparison.Ordinal) == true;
    }

    internal sealed partial class HistoryRecorder
    {
        internal void HeistProgress(Controller player, HeistProgressKind kind, int amount = 1)
        {
            if (amount > 0 && _game.IsHeistEncounter && player == _game.Player1)
                Store.Append(new HeistProgressFact(Seq, Turn, player.Id, Active, kind, amount));
        }
    }
}
