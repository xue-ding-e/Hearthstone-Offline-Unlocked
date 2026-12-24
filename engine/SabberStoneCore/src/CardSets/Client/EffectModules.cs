using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client
{
    /// <summary>Typed card modules keyed by dbfId, applied after legacy definitions are loaded.</summary>
    public static class EffectModules
    {
        private static readonly Dictionary<int, string> Modules = new Dictionary<int, string>();
        private static readonly IReadOnlyDictionary<int, string> Registry = new ReadOnlyDictionary<int, string>(Modules);
        public static IReadOnlyDictionary<int, string> ByDbfId { get { _ = Cards.Count; return Registry; } }

        internal static void Apply(Dictionary<string, Card> cards)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                var card = cards[id];
                if (card.AssetId != dbfId) throw new InvalidOperationException("Effect module identity mismatch: " + id);
                configure?.Invoke(card);
                if (card.Dormant != null) Actions.DormantRules.Validate(card, cards);
                Modules.Add(dbfId, id);
            }
            Register(BuildABeast.DbfId, "ICC_828p", BuildABeast.Configure);

            ClassHeroes.Apply(Register);
            Adventures.DungeonRunCards.Apply(Register);
            Adventures.MonsterHuntCards.Apply(Register);
            Adventures.NefarianRisesCards.Apply(Register);
            Adventures.LeagueRevivalCards.Apply(Register);

            void RegisterAdventure(string id, Action<Card> configure)
            {
                if (!cards.TryGetValue(id, out var card))
                    throw new InvalidOperationException("Missing adventure card definition: " + id);
                Register(card.AssetId, id, configure);
            }
            Adventures.SharedAdventureCards.Apply(RegisterAdventure);
            Adventures.DalaranHeistCards.Apply(RegisterAdventure);
            Adventures.TombsOfTerrorCards.Apply(RegisterAdventure);

            Register(1754, "PRO_001", Adventures.DalaranHeist.EliteTaurenChieftain.Configure);
            Register(1843, "PRO_001a", Adventures.DalaranHeist.EliteTaurenChieftain.ConfigureIAmMurloc);
            Register(1845, "PRO_001b", Adventures.DalaranHeist.EliteTaurenChieftain.ConfigureRoguesDoIt);
            Register(1846, "PRO_001c", Adventures.DalaranHeist.EliteTaurenChieftain.ConfigurePowerOfTheHorde);
            Register(1844, "PRO_001at", card => card.Implemented = true);
            Register(50095, "TRL_318", Adventures.DalaranHeist.HexLordMalacrass.Configure);
            Sets.Legacy.LegacyWildCards.Apply(Register);
            Sets.Legacy.LegacyLootCards.Apply(Register);

            Sets.LocationCards.Apply(Register);
            WildModules.Apply(Register);
            Sets.Wild.SharedLackeys.Apply(Register, Registry);
            // Per-set registries also define the collectible stress corpus.
            void RegisterStandard(int dbfId, string id, Action<Card> configure)
            {
                Register(dbfId, id, configure);
                StandardSets.Record(cards[id]);
            }
            Sets.BECards.Apply(RegisterStandard);
            Sets.CataclysmCards.Apply(RegisterStandard);
            Sets.EmeraldDreamCards.Apply(RegisterStandard);
            Sets.EscapeFromVioletHoldCards.Apply(RegisterStandard);
            Sets.TheLostCityCards.Apply(RegisterStandard);
            Sets.TimeTravelCards.Apply(RegisterStandard);
            // Current CORE cards whose legacy originals are unscripted register like Standard set cards.
            Sets.CoreNeutralACards.Apply(RegisterStandard);
            Sets.CoreNeutralBCards.Apply(RegisterStandard);
            Sets.CorePriestPaladinCards.Apply(RegisterStandard);
            Sets.CoreMageWarriorShamanCards.Apply(RegisterStandard);
            Sets.CoreDemonHunterCards.Apply(RegisterStandard);
            Sets.CoreHunterRogueCards.Apply(RegisterStandard);
            Sets.CoreDruidWarlockCards.Apply(RegisterStandard);
            Sets.CoreDeathKnightCards.Apply(RegisterStandard);

            StandardCardAttribute.Apply(RegisterStandard);

            // Components retain their data and legacy dynamic-card composition, not empty replacement powers.
            foreach (var component in BuildABeast.Components) Register(component.Key, component.Value);
        }
    }
}
