using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;

namespace SabberStoneCore.Auras
{
	public class SummoningPortalAura : Aura
	{
		private readonly bool _deathrattleOnly;

		public SummoningPortalAura(bool deathrattleOnly = false) : base(AuraType.HAND)
		{
			_deathrattleOnly = deathrattleOnly;
		}

		private SummoningPortalAura(SummoningPortalAura prototype, IPlayable owner) : base(prototype, owner)
		{
			_deathrattleOnly = prototype._deathrattleOnly;
		}

		public override void Activate(IPlayable owner, bool cloning = false)
		{
			var instance = new SummoningPortalAura(this, owner);
			owner.OngoingEffect = instance;
			owner.Controller.HandZone.Auras.Add(instance);
			owner.Game.Auras.Add(instance);
			if (!cloning)
				instance.AuraUpdateInstructionsQueue.Enqueue(new AuraUpdateInstruction(Instruction.AddAll), 1);
		}

		public override void Update()
		{
			bool addAllProcessed = false;
			while (AuraUpdateInstructionsQueue.Count > 0)
			{
				AuraUpdateInstruction inst = AuraUpdateInstructionsQueue.Dequeue();
				switch (inst.Instruction)
				{
					case Instruction.RemoveAll:
						RemoveAll();
						return;
					case Instruction.AddAll:
						addAllProcessed = true;
						AddAll();
						break;
					case Instruction.Add:
						if (addAllProcessed) break;
						Apply(inst.Src);
						if (!_deathrattleOnly) AppliedEntityIdCollection.Add(inst.Src.Id);
						break;
					case Instruction.Remove:
						if (!AppliedEntityIdCollection.Remove(inst.Src.Id))
							break;
						if (_deathrattleOnly) RefreshDeathrattle(inst.Src, Game);
						else DeApply(inst.Src);
						break;
				}
			}
		}

		private void AddAll()
		{
			Owner.Controller.HandZone.ForEach(p =>
			{
				Apply(p);
				if (!_deathrattleOnly) AppliedEntityIdCollection.Add(p.Id);
			});
		}

		private void RemoveAll()
		{
			if (_deathrattleOnly)
			{
				Game.Auras.Remove(this);
				// Recompute against the remaining providers before forgetting the affected hand cards.
				AppliedEntityIdCollection.ForEach(Game, (id, game) =>
				{
					if (game.IdEntityDic.TryGetValue(id, out IPlayable entity))
						RefreshDeathrattle(entity, game, Owner.Id);
				});
				AppliedEntityIdCollection.Clear();
				return;
			}
			AppliedEntityIdCollection.ForEach(Game.IdEntityDic,
				(i, dict) => DeApply(dict[i]));
			Game.Auras.Remove(this);
		}

		private void Apply(IPlayable playable)
		{
			if (!(playable is Minion m)) return;
			if (_deathrattleOnly)
			{
				if (!m.HasDeathrattle) return;
				if (!AppliedEntityIdCollection.Contains(m.Id))
					AppliedEntityIdCollection.Add(m.Id);
				RefreshDeathrattle(m, Game);
				return;
			}

			// Portals stack before other discounts and share a floor. A printed zero stays zero.
			int reduction = PortalReduction(m, CostRules.ScalarAuraApplications(m) + 1) - CostRules.ScalarReduction(m);
			CostRules.BeginScalarAura(m, reduction);
			m.SetCostValue((m._modifiedCost ?? m.Card.Cost) - reduction, false);
			m._costManager?.QueueUpdate();
		}

		private static void RefreshDeathrattle(IPlayable playable, Game game, int removedProvider = 0)
		{
			if (!(playable is Minion m)) return;

			if (m._costOverlay != null)
			{
				var toRemove = m._costOverlay.Modifiers
					// A transformed provider no longer has the Experimenter definition.
					.Where(mod => (removedProvider != 0 && mod.EnchantmentId == removedProvider) ||
						game.IdEntityDic.TryGetValue(mod.EnchantmentId, out IPlayable e) &&
						e.Card.Power?.Aura is SummoningPortalAura spa && spa._deathrattleOnly)
					.Select(mod => mod.Handle)
					.ToArray();
				foreach (long handle in toRemove)
					CostRules.RemoveApplication(m, handle);
			}

			int count = 0;
			int ownerId = 0;
			for (int i = 0; i < game.Auras.Count; i++)
			{
				if (game.Auras[i] is SummoningPortalAura aura && aura._deathrattleOnly && aura.On
					&& aura.Owner.Controller == m.Controller
					&& aura.AppliedEntityIdCollection.Contains(m.Id))
				{
					count++;
					if (ownerId == 0) ownerId = aura.Owner.Id;
				}
			}

			if (count > 0)
			{
				int reduction = Math.Min(3 * count, Math.Max(0, m.Cost - 1));
				if (reduction > 0)
					CostRules.AddModifier(m, EffectOperator.SUB, reduction, int.MaxValue, ownerId);
			}
		}

		private new static void DeApply(IPlayable playable)
		{
			if (!(playable is Minion m) || CostRules.ScalarAuraApplications(m) == 0) return;
			int reduction = CostRules.ScalarReduction(m) - PortalReduction(m, CostRules.ScalarAuraApplications(m) - 1);
			m.SetCostValue((m._modifiedCost ?? m.Card.Cost) + reduction, false);
			CostRules.EndScalarAura(m, reduction);
			m._costManager?.QueueUpdate();
		}

		private static int PortalReduction(Minion minion, int portalCount) =>
			Math.Min(2 * portalCount, Math.Max(0, minion.Card.Cost - 1));

		public override void Clone(IPlayable clone)
		{
			Activate(clone, true);
		}
	}
}
