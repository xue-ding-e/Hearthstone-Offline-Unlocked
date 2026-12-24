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
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	/// <summary>
	/// Reveals the card at the top of the task stack through <see cref="Generic.RevealCardBlock"/>
	/// (REVEAL_CARD block with SHOW_ENTITY / HIDE_ENTITY). Does nothing when the stack is empty, so cards
	/// whose deck has no eligible card (Spiteful Summoner, Dragon's Fury, Deadly Arsenal) reveal nothing.
	/// </summary>
	public class RevealStackTask : SimpleTask
	{
		public override TaskState Process(in Game game, in Controller controller, in IEntity source, in IPlayable target,
			in TaskStack stack = null)
		{
			if (stack?.Playables == null || stack.Playables.Count == 0)
				return TaskState.COMPLETE;

			using var historyShuffle = game.Facts.Shuffle(controller.Id);
			Generic.RevealCardBlock((IPlayable)source, stack.Playables[0]);
			return TaskState.COMPLETE;
		}
	}
}
