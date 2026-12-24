using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class BladedGauntlet
    {
        internal const int DbfId = 129222;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            Weapon.ArmorAttackWeapon = card;
            card.Power = new Power {
                Aura = new Aura(AuraType.HERO, new Effect(GameTag.CANNOT_ATTACK_HEROES, EffectOperator.SET, 1))
            };
        }
    }
}
