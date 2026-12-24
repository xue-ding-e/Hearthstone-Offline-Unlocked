using System.Linq;
using System.Collections.Generic;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    /// <summary>Player-play qualification and durable repeat/payload state; completion owns execution.</summary>
    public static class RepeatRules
    {
        internal const GameTag Origin = (GameTag)32109, SchoolMask = (GameTag)32110, TargetWitness = (GameTag)32111;
        internal const GameTag Remaining = (GameTag)32100, PrimaryDone = (GameTag)32101,
            TargetDefinition = (GameTag)32102, ChooseBoth = (GameTag)32108, Payload = (GameTag)32103, Charge = (GameTag)32104;
        public const GameTag OneCost = (GameTag)32105, OtherClass = (GameTag)32106;
        public const GameTag PlayedCost = (GameTag)32107;
        public static bool IsInternalTag(GameTag tag) => (int)tag >= 32100 && (int)tag <= 32123;

        private const GameTag PowerSource = (GameTag)32112, PowerRemaining = (GameTag)32113,
            PowerTarget = (GameTag)32114, PowerTargetDefinition = (GameTag)32115, PowerChoice = (GameTag)32116,
            PowerOptions = (GameTag)32117, PowerTargetWitness = (GameTag)32118;
        private const int BothOptions = 1, ComboActivation = 2;

        // Counts the Hero Power effects being resolved for a player; present only while one resolves (never left in the state).
        private const GameTag HeroPowerResolving = (GameTag)32122;
        internal static void BeginHeroPowerEffect(Controller owner) => owner[HeroPowerResolving] = owner[HeroPowerResolving] + 1;
        internal static void EndHeroPowerEffect(Controller owner)
        {
            if (owner[HeroPowerResolving] > 1) owner[HeroPowerResolving] = owner[HeroPowerResolving] - 1;
            else owner.NativeTags.Remove(HeroPowerResolving);
        }
        /// <summary>True while a Hero Power of <paramref name="owner"/> resolves its effect (not its Inspire): cards drawn now are "drawn from your Hero Power".</summary>
        public static bool IsResolvingHeroPower(Controller owner) => owner[HeroPowerResolving] > 0;

        public static bool DoublesHeroPower(Controller owner) => owner.BoardZone.Any(m => m.Card.Id == "TIME_064"
            && !m.IsSilenced && !m.IsDormant && !m.ToBeDestroyed);

        public static bool DoublesEndEffect(IPlayable source) => DoublesHeroPower(source.Controller)
            && (!(source is HeroPower power) || !power.IsPassiveHeroPower && !ImbueRules.IsPassivePower(power.Card));

        internal static readonly Tasks.SimpleTasks.CustomTask EndEffectBoundary = new Tasks.SimpleTasks.CustomTask(
            (game, controller, source, target, stack) => game.DeathProcessingAndAuraUpdate());

        internal static void BeginHeroPower(HeroPower power, ICharacter target, int chooseOne)
        {
            var owner = power.Controller;
            owner[PowerSource] = power.Id; owner[PowerRemaining] = 2;
            owner[PowerTarget] = target?.Id ?? 0; owner[PowerTargetDefinition] = target?.Card.AssetId ?? 0;
            owner[PowerChoice] = chooseOne;
            owner[PowerOptions] = (Generic.UsesChooseBoth(power) ? BothOptions : 0)
                | (BasicHeroPowerRules.Activation(power) == PowerActivation.COMBO ? ComboActivation : 0);
            if (target != null) target[PowerTargetWitness] = power.Id;
            ContinueHeroPower(owner);
        }

        internal static void ContinueHeroPower(Controller owner)
        {
            if (owner[PowerSource] == 0) owner = owner.Opponent;
            if (owner[PowerSource] == 0 || Generic.SpellBodyPending(owner.Game)) return;
            var game = owner.Game;
            var power = (HeroPower)game.IdEntityDic[owner[PowerSource]];
            while (owner[PowerRemaining] > 0 && game.State != State.COMPLETE)
            {
                owner[PowerRemaining]--;
                ICharacter target = null;
                if (game.IdEntityDic.TryGetValue(owner[PowerTarget], out var entity) && entity is ICharacter character
                    && entity.Card.AssetId == owner[PowerTargetDefinition] && entity[PowerTargetWitness] == power.Id
                    && (character == character.Controller.Hero || character.Zone == character.Controller.BoardZone)
                    && power.IsValidPlayTarget(character)) target = character;
                if (owner[PowerTarget] != 0 && target == null) break;
                game.TaskQueue.StartEvent();
                BeginHeroPowerEffect(owner);
                try
                {
                    int options = owner[PowerOptions];
                    var activation = (options & ComboActivation) != 0 ? PowerActivation.COMBO : PowerActivation.POWER;
                    BasicHeroPowerRules.ActivateEffect(power, target, owner[PowerChoice], activation, (options & BothOptions) != 0);
                }
                finally { EndHeroPowerEffect(owner); }
                game.TaskQueue.EndEvent();
                game.DeathProcessingAndAuraUpdate();
                if (Generic.SpellBodyPending(game)) return;
            }
            if (game.IdEntityDic.TryGetValue(owner[PowerTarget], out var witness) && witness[PowerTargetWitness] == power.Id)
                witness.NativeTags.Remove(PowerTargetWitness);
            foreach (var tag in new[] { PowerSource, PowerRemaining, PowerTarget, PowerTargetDefinition, PowerChoice, PowerOptions })
                owner.NativeTags.Remove(tag);
            BasicHeroPowerRules.FinishActivation(power);
        }

        // Definition-only metadata, like ColossalRules; never contains games or entity instances.
        private static readonly Dictionary<int, GameTag> Sources = new Dictionary<int, GameTag>();
        public static void Declare(Card card, GameTag kind) => Sources[card.AssetId] = kind;
        private static bool HasSource(Controller controller, GameTag kind) => controller.BoardZone.Any(m =>
            !m.IsSilenced && !m.IsDormant && !m.ToBeDestroyed && Sources.TryGetValue(m.Card.AssetId,out var declared) && declared == kind);

        private static readonly Dictionary<int, int> OverloadPowerCasts = new Dictionary<int, int>();
        internal static void DeclareOverloadPower(Card heroPower, int extraCasts = 1)
        {
            if (extraCasts < 1) throw new System.ArgumentOutOfRangeException(nameof(extraCasts));
            OverloadPowerCasts.Add(heroPower.AssetId, extraCasts);
        }

        public static int QualifiedSource(IPlayable card, int cost)
        {
            if (!(card is Spell)) return 0;
            if (OverloadPowerCasts.Count != 0 && card.Card.HasOverload && card.Controller.Hero?.HeroPower is HeroPower power
                && OverloadPowerCasts.ContainsKey(power.Card.AssetId)) return power.Id;
            bool other = card.Card.Class != CardClass.NEUTRAL && !CardClassRules.IsAllowedInDeck(card.Card,card.Controller.HeroClass);
            return card.Controller.BoardZone.FirstOrDefault(m => !m.IsSilenced && !m.IsDormant && !m.ToBeDestroyed &&
                (m.Card.Id == "TIME_852t1" && card.Card[GameTag.SPELL_SCHOOL] == 1
                    && card.Controller.BoardZone.Any(dragon => dragon != m && dragon.Card.IsRace(Race.DRAGON) && !dragon.IsDormant && !dragon.ToBeDestroyed)
                || Sources.TryGetValue(m.Card.AssetId,out var kind) && (kind == OneCost && cost == 1 || kind == OtherClass && other)))?.Id ?? 0;
        }

        // A live repeat source grants a cast at the witnessed target, including a victim
        // killed by the primary cast. Keep any earlier grant's provenance when sources stack.
        internal static void AddCast(Spell spell, IPlayable source)
        {
            spell[Remaining]++;
            if (spell[Origin] == 0) spell[Origin] = source.Id;
        }

        public static void Grant(Controller controller, IPlayable source, string enchantment, int count = 1, int schools = 0)
        {
            var entry = Enchantment.GetInstance(controller, source, controller, Cards.FromId(enchantment), count);
            entry[SchoolMask] = schools;
            entry[Charge] = 1;
        }

        public static void Mark(IPlayable spell, IPlayable source, string enchantment)
        {
            var entry = Enchantment.GetInstance(spell.Controller, source, spell, Cards.FromId(enchantment));
            entry[Charge] = 1;
        }

        internal static void RevealMarks(Spell spell)
        {
            if (!spell.Game.History || spell.IsSecret) return;
            foreach (var entry in spell.AppliedEnchantments?.Where(e => e[Charge] != 0 || e[Payload] != 0) ?? Enumerable.Empty<Enchantment>())
                spell.Game.PowerHistory.Add(new PowerHistoryShowEntity { Entity = PowerHistoryBuilder.FullEntity(entry).Entity });
        }

        // A trial's two selected effects belong to the played entity. Two trials with the
        // same printed id can have different recipes. Never guess a recipe by card id alone.
        internal static Spell SpellFromPlay(Controller owner, Card card, int sourceId, EntityData tags = null)
        {
            IPlayable source = null;
            if (ObjectiveRules.NeedsComposition(card) &&
                (sourceId <= 0 || !owner.Game.IdEntityDic.TryGetValue(sourceId, out source) ||
                 !source.Card.IsSameCardAs(card) || source[GameTag.MODULAR_ENTITY_PART_1] == 0 ||
                 source[GameTag.MODULAR_ENTITY_PART_2] == 0))
                return null;

            var fresh = (Spell)Entity.FromCard(owner, card, tags);
            if (source != null) ObjectiveRules.CopyComposition(source, fresh);
            return fresh;
        }

        public static void GrantPayload(Controller controller, IPlayable source, string enchantment)
        {
            var entry = Enchantment.GetInstance(controller, source, controller, Cards.FromId(enchantment));
            entry[Payload] = 1;
        }

        internal static void Capture(IPlayable source, int cost, int origin)
        {
            if (source is Minion && HasSource(source.Controller,OneCost)) source[PlayedCost] = cost;
            if (!(source is Spell spell)) return;
            var marked = spell.AppliedEnchantments?.FirstOrDefault(e => e[Charge] != 0);
            if (origin != 0 || marked != null)
            {
                int extraCasts = origin != 0 && OverloadPowerCasts.Count != 0
                    && source.Game.IdEntityDic.TryGetValue(origin, out var actor) && actor is HeroPower power
                    && OverloadPowerCasts.TryGetValue(power.Card.AssetId, out int casts) ? casts : 1;
                spell[Remaining] = extraCasts;
                spell[Origin] = marked?.Id ?? origin;
            }
            int school = spell.Card[GameTag.SPELL_SCHOOL];
            foreach (var entry in source.Controller.AppliedEnchantments?.OrderBy(e => e.OrderOfPlay).ToArray() ?? new Enchantment[0])
            {
                if (entry[Charge] != 0)
                {
                    int schools = entry[SchoolMask];
                    if (schools != 0 && (school <= 0 || (schools & (1 << school)) == 0)) continue;
                    if (spell[Remaining] == 0) spell[Remaining] = 1;
                    spell[Origin] = entry.Id;
                    if (schools != 0)
                    {
                        entry[SchoolMask] = schools & ~(1 << school);
                        if (entry[SchoolMask] == 0) entry.Remove();
                    }
                    else if (--entry[GameTag.TAG_SCRIPT_DATA_NUM_1] <= 0) entry.Remove();
                }
                else if (entry[Payload] != 0 && school == 6)
                {
                    var captured = Enchantment.GetInstance(source.Controller, entry.Creator, spell, entry.Card);
                    captured[Payload] = 1;
                    entry.Remove();
                }
            }
        }

        internal static bool IsRepeating(IEntity source) => source.Game.SpellCompletion?.SourceId == source.Id && source[PrimaryDone] != 0;

        internal static ICharacter Target(Spell spell, int id, int chooseOne)
        {
            if (id == 0 || !spell.Game.IdEntityDic.TryGetValue(id, out var entity) || !(entity is ICharacter target) ||
                entity.Card.AssetId != spell[TargetDefinition] || entity[TargetWitness] != spell.Id) return null;
            // Retail (Tyrande/Efflorescence clips): if the earlier cast killed its target, a granted repeat
            // (tracked by Origin) still fires at that same victim from the graveyard. The
            // witness and definition checks above already pin it to the entity chosen at play time, so a
            // transform, a vanish or a moved target never qualifies; a target that never existed keeps
            // returning null, and an ungranted leftover Remaining re-validates the dead target like a live
            // one (RepeatLostTarget pins: no second draw, no excess copy). The corpse hit itself resolves
            // damage in TakeDamage under the same pins (active repeat, witnessed victim): no Overkill and
            // no re-death, so the corpse's Deathrattle fires only from its original passing.
            bool earlierVictim = spell[Origin] != 0 && target is Minion && target.Zone == target.Controller.GraveyardZone;
            if (earlierVictim) return target;
            if (!(target == target.Controller.Hero || target.Zone == target.Controller.BoardZone)) return null;
            if (spell.ChooseOne && spell[ChooseBoth] != 0)
                return spell.GetChooseBothPlayTargets().Contains(target) ? target : null;
            var branch = spell.ChooseOne && chooseOne > 0 ? spell.ChooseOnePlayables[chooseOne - 1] : spell;
            return branch.IsValidPlayTarget(target) ? target : null;
        }

        internal static void RunPayloads(Spell spell)
        {
            foreach (var entry in spell.AppliedEnchantments?.Where(e => e[Payload] != 0).OrderBy(e => e.OrderOfPlay).ToArray() ?? new Enchantment[0])
            {
                spell.Game.DeathProcessingAndAuraUpdate();
                if (spell.Game.State == State.COMPLETE) break;
                entry.Remove();
                if (spell.Game.History) spell.Game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER,entry.Id,"",0,0));
                spell.Game.TaskQueue.StartEvent();
                entry.Card.Power.PowerTask.Process(spell.Game, spell.Controller, spell, null);
                spell.Game.ProcessTasks();
                spell.Game.TaskQueue.EndEvent();
                if (spell.Game.History) spell.Game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
                spell.Game.DeathProcessingAndAuraUpdate();
            }
        }

        internal static void Clear(Spell spell)
        {
            int targetId = spell.Game.SpellCompletion?.SourceId == spell.Id ? spell.Game.SpellCompletion.TargetId : 0;
            if (targetId != 0 && spell.Game.IdEntityDic.TryGetValue(targetId,out var target) && target[TargetWitness] == spell.Id)
                target[TargetWitness] = 0;
            spell[Remaining] = spell[PrimaryDone] = spell[TargetDefinition] = spell[ChooseBoth] = spell[Origin] = 0;
            foreach (var entry in spell.AppliedEnchantments?.Where(e => e[Payload] != 0).ToArray() ?? new Enchantment[0]) entry.Remove();
        }
    }
}
