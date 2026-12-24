using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class SlimeEm
    {
        internal const int DbfId = 127092;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                var friendly = c.BoardZone.GetAll().Select(m => (m.Card, Factor: HeraldRules.SoldierFactor(m as Minion))).ToArray();
                var enemy = c.Opponent.BoardZone.GetAll().Select(m => (m.Card, Factor: HeraldRules.SoldierFactor(m as Minion))).ToArray();
                new DestroyTask(EntityType.ALLMINIONS).Process(g, c, s, t, stack);
                g.DeathProcessingAndAuraUpdate();
                GiveSpell(c, (IPlayable)s, friendly);
                GiveSpell(c.Opponent, (IPlayable)s, enemy);
            }) };
        }

        private static void GiveSpell(Controller owner, IPlayable source, (Card Card, int Factor)[] minions)
        {
            if (owner.HandZone.IsFull) return;
            var spell = Generic.DrawCard(owner, Cards.FromId("CAP_805t"));
            foreach (var minion in minions)
            {
                var capture = Enchantment.GetInstance(owner, source, spell, Cards.FromId("CAP_805e"));
                capture.CapturedCard = minion.Card;
                HeraldRules.CaptureFactor(capture, minion.Factor);
            }
        }

        internal static void ConfigureEctoplasm(Card card)
        {
            card.Implemented = true;
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                foreach (var capture in ((IPlayable)s).AppliedEnchantments?.Where(e => e.Card.Id == "CAP_805e").ToArray() ?? Array.Empty<Enchantment>())
                {
                    if (c.BoardZone.IsFull) break;
                    var summoned = (Minion)Entity.FromCard(c, capture.CapturedCard, new EntityData {
                        [GameTag.ZONE] = (int)Zone.PLAY, [GameTag.DISPLAYED_CREATOR] = s.Id
                    });
                    HeraldRules.ApplyCapturedTier(capture, summoned);
                    Generic.SummonBlock(g, summoned, -1, s);
                }
            }) };
        }
    }
}
