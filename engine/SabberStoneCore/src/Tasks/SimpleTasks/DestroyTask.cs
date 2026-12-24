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
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	public class DestroyTask : SimpleTask
	{
		private readonly bool _forcedDeathPhase;
		private readonly EntityType _type;
        internal EntityType TargetType => _type;

		public DestroyTask(EntityType entityType, bool forcedDeathPhase = false)
		{
			_type = entityType;
			_forcedDeathPhase = forcedDeathPhase;
		}

		public override TaskState Process(in Game game, in Controller controller, in IEntity source,
			in IPlayable target,
			in TaskStack stack = null)
		{
            var targets = IncludeTask.GetEntities(_type, in controller, source, target, stack?.Playables);
            // Deadly Shot's native missile reads the POWER block's initial target.
            if (game.History && _type == EntityType.STACK && source is Spell &&
                (source.Card.Id is "EX1_617" or "CORE_EX1_617") &&
                game.PowerHistory.CurrentBlock is Kettle.PowerHistoryBlockStart power &&
                power.BlockType == BlockType.POWER && power.Source == source.Id && power.Target == 0 &&
                targets.Count == 1)
            {
                power.Target = targets[0].Id;
                game.PowerHistory.TargetRange(targets, _type);
            }
			foreach (IPlayable p in targets)
            {
                Actions.DeathContextRules.RecordDestroy(p, source);
                p.Destroy();
            }

			if (_forcedDeathPhase) game.DeathProcessingAndAuraUpdate();

			return TaskState.COMPLETE;
		}
	}
}
