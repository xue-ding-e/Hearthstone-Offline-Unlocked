#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2019 SabberStone Team, darkfriend77 & rnilva
//
// SabberStone is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as
// published by the Free Software Foundation, either version 3 of the
// License.
// SabberStone is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
#endregion

using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;

namespace SabberStoneCore.Model.Zones
{
	public class GraveyardZone : UnlimitedZone
	{
		public GraveyardZone(Controller controller) : base(controller, Zone.GRAVEYARD)
		{
		}

		private GraveyardZone(Controller c, GraveyardZone zone) : base(c, zone)
		{
		}

		public override void Add(IPlayable entity, int zonePosition = -1)
		{
			// Both minion-only and mixed board deaths admit the corpse here before resolving its Deathrattles.
			if (!Game.HistoricalCardReplay && entity is Minion { ToBeDestroyed: true, HasDeathrattle: true } minion
			    && minion.Power?.DeathrattleTask == SpecificTask.ImmortalPrelate
			    && minion.AppliedEnchantments is { Count: > 0 } enchantments)
			{
				var retained = enchantments.Where(e => !Generic.AuraAttachment(e.Creator?.OngoingEffect, e.Card)).ToArray();
				foreach (var attachment in retained)
					if (attachment.Power.Trigger != null && attachment.ActivatedTrigger != null)
						attachment.NativeTags[Minion.PendingPrelateTrigger] = 1;
				Game.PrelateDeathEnchantments[minion.Id] = retained;
			}

			base.Add(entity, zonePosition);
            Actions.PayloadRules.WeaponRemoved(entity as Weapon);
			RemoveEnchantments(entity);
		}

		internal void RemoveEnchantments(IPlayable entity)
		{
			// Add enchantments here.
			List<Enchantment> enchantments = entity.AppliedEnchantments;
			if (enchantments == null) return;
			for (int i = enchantments.Count - 1; i >= 0; i--)
			{
				Enchantment e = enchantments[i];
				e.Remove();
				if (e.Card.Modular && e[Actions.BonusEffects.State] == 0)
					enchantments.Add(e);
			}
		}

		public GraveyardZone Clone(Controller c)
		{
			return new GraveyardZone(c, this);
		}
	}
}
