using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    // Rules an adventure boss brings with its hero (Dungeon Run), registered by hero card: a snapshot or clone keeps them with
    // the hero, and no other game is touched (both tables stay empty unless such a hero card is defined).
    public static class BossRules
    {
        private static readonly Dictionary<int, int> HoldUntilTurn = new Dictionary<int, int>();
        private static readonly HashSet<int> NoDraws = new HashSet<int>();
        private static readonly HashSet<int> AvoidHeroDamage = new HashSet<int>();
        private static readonly HashSet<int> StandingTriggers = new HashSet<int>();
        private static readonly Dictionary<int, string> Partners = new Dictionary<int, string>();
        // The client mission script's events for a hero coming in (MISSION_EVENT on the game entity): its voice line, and the
        // name banner refreshed to the hero now in play.
        private static readonly Dictionary<string, (int TagIn, int TakeOver)> PartnerEvents = new Dictionary<string, (int, int)>();
        private static readonly (string Card, int Count)[] BeastlyPeteDeck = {
            ("GILA_BOSS_99t2", 2), ("OG_047", 2), ("GIL_637", 2), ("CS2_011", 2), ("CS2_012", 2),
            ("EX1_570", 2), ("LOOT_054", 2), ("AT_039", 2), ("CFM_316", 3), ("CFM_333", 1),
            ("EX1_534", 2), ("FP1_002", 2), ("ICC_812", 2), ("ICC_031", 2), ("ICC_905", 2)
        };

        // Tag-team partners (George and Karl), on the controller: the partner off the board keeps his Damage and Armor here,
        // and PartnerDown is set once he has been defeated. Private: never sent to the client.
        private const GameTag PartnerDamage = (GameTag)34700, PartnerArmor = (GameTag)34701, PartnerDown = (GameTag)34702;
        // 34703: RunProgressRules.Progress (the run's defeated bosses, on the player).
        internal const GameTag HeistQuestTurns = (GameTag)34706;
        public static bool IsInternalTag(GameTag tag) => (int)tag >= 34700 && (int)tag <= 34703 || tag == HeistQuestTurns
            || Model.Rewind.TimeResetRules.IsInternalTag(tag);

        // The hero plays no cards before its Nth turn (A. F. Kay: none before her sixth; Tad: never).
        internal static void HoldCardsUntilTurn(Card hero, int turn) => HoldUntilTurn[hero.AssetId] = turn;

        // The hero draws nothing: no opening hand, no draw at the start of its turns (Tad, Treasure Vault, Buried Finley).
        internal static void MarkDrawsNothing(Card hero) => NoDraws.Add(hero.AssetId);

        // The hero will not directly attack or target the enemy hero (Reno Jackson in League of Explorers: Revived!).
        internal static void MarkAvoidsEnemyHero(Card hero) => AvoidHeroDamage.Add(hero.AssetId);
        public static bool AvoidsEnemyHero(Controller controller) =>
            AvoidHeroDamage.Count != 0 && controller?.Hero != null && AvoidHeroDamage.Contains(controller.Hero.Card.AssetId);

        // A usable Hero Power whose trigger is live from the start of the game too (Tad's Catch and Release notes damage to
        // him); passive powers get theirs anyway.
        internal static void MarkStandingTrigger(Card heroPower) => StandingTriggers.Add(heroPower.AssetId);
        public static bool HasStandingTrigger(Card heroPower) => StandingTriggers.Count != 0 && StandingTriggers.Contains(heroPower.AssetId);

        // The hero has a partner who takes over when he is defeated, and with whom a Tag Team swaps him.
        internal static void MarkPartner(Card hero, string partnerHeroId) => Partners[hero.AssetId] = partnerHeroId;

        // missionEvents: the events the client's mission script plays when this hero is tagged in, and when it takes over
        // from its defeated partner.
        internal static void MarkPartnerEvents(Card hero, int tagIn, int takeOver) => PartnerEvents[hero.Id] = (tagIn, takeOver);

        private static string PartnerOf(Controller c) =>
            Partners.Count != 0 && c.Hero != null && c[PartnerDown] == 0 && Partners.TryGetValue(c.Hero.Card.AssetId, out string id) ? id : null;

        public static bool CanSwapPartner(Controller c) => PartnerOf(c) != null;

        // Tag Team: the partner comes in with the Damage and Armor he had; the hero going out keeps his for later.
        internal static void SwapPartner(Controller c)
        {
            string partner = PartnerOf(c);
            if (partner == null) return;
            int damage = c[PartnerDamage], armor = c[PartnerArmor];
            c[PartnerDamage] = c.Hero.Damage;
            c[PartnerArmor] = c.Hero.Armor;
            BringIn(c, partner, damage, armor, takingOver: false);
        }

        // A defeated hero with a partner still standing: the partner takes over the board (CheckDeadHeroes, before the game
        // can end), once.
        internal static void TagInPartners(Game game)
        {
            if (Partners.Count == 0 || game.State == State.COMPLETE) return;
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                if (!owner.Hero.ToBeDestroyed || owner.PlayState == PlayState.CONCEDED) continue;
                string partner = PartnerOf(owner);
                if (partner == null) continue;
                owner[PartnerDown] = 1;
                BringIn(owner, partner, owner[PartnerDamage], owner[PartnerArmor], takingOver: true);
                owner.PlayState = PlayState.PLAYING;
            }
        }

        // George and Karl have no hero auras or power triggers. Reuse the HeroSwapRules hooks if a partner has either.
        private static void BringIn(Controller c, string heroId, int damage, int armor, bool takingOver)
        {
            // Created in PLAY (as retail's hero swaps): the client's swap spell (TagTeamSwapSpell, a HeroSwapSpell) applies only
            // the new hero's FULL_ENTITY before it looks up the hero's zone; created zoneless and moved after, the hero had no
            // zone there, the spell threw and the match froze.
            // He also arrives with the Damage and Armor he left with in that FULL_ENTITY, not as a later hit (30 -> 19).
            var tags = new EntityData { [GameTag.ZONE] = (int)Zone.PLAY };
            if (damage != 0) tags[GameTag.DAMAGE] = damage;
            if (armor != 0) tags[GameTag.ARMOR] = armor;
            c.AddHeroAndPower(Cards.FromId(heroId), null, tags);
            if (PartnerEvents.TryGetValue(heroId, out var events))
            {
                int missionEvent = takingOver ? events.TakeOver : events.TagIn;
                if (missionEvent != 0) c.Game[GameTag.MISSION_EVENT] = missionEvent;
            }
        }

        internal static bool HoldsCards(IPlayable target)
        {
            if (HoldUntilTurn.Count == 0) return false;
            var hero = target.Controller.Hero;
            // TurnsTaken counts the turn under way: on the hero's first turn it is 1.
            return hero != null && HoldUntilTurn.TryGetValue(hero.Card.AssetId, out int turn)
                && target.Game.HistoryFacts.Query.TurnsTaken(target.Controller.Id) < turn;
        }

        internal static bool DrawsNothing(Card hero) => hero != null && NoDraws.Contains(hero.AssetId);
        public static bool DrawsNothing(Controller controller) =>
            NoDraws.Count != 0 && controller.Hero != null && NoDraws.Contains(controller.Hero.Card.AssetId);

        private static readonly CardDefinitionSet SuppressOpponentTurnDraw = new CardDefinitionSet();
        internal static void SkipOpponentTurnDraw(Card hero) => SuppressOpponentTurnDraw.Add(hero);
        internal static bool SkipsTurnDraw(Controller player) => !SuppressOpponentTurnDraw.IsEmpty
            && SuppressOpponentTurnDraw.Includes(player.Opponent.Hero?.Card);

        private static readonly Dictionary<int, Action<Controller>> DeathReplacements = new Dictionary<int, Action<Controller>>();
        internal static void ReplaceDeath(Card hero, Action<Controller> effect) => DeathReplacements.Add(hero.AssetId, effect);
        internal static void TryReplaceDeaths(Game game)
        {
            if (DeathReplacements.Count == 0 || game.State == State.COMPLETE) return;
            TryReplaceDeath(game.Player1);
            TryReplaceDeath(game.Player2);
        }

        private static void TryReplaceDeath(Controller owner)
        {
            if (owner.Hero.ToBeDestroyed && owner.PlayState != PlayState.CONCEDED && owner.Game.State != State.COMPLETE
                && DeathReplacements.TryGetValue(owner.Hero.Card.AssetId, out var effect))
                effect(owner);
        }

        internal static void TransformCrookedPete(Controller owner)
        {
            var oldHero = owner.Hero;
            if (oldHero.Card.Id != "GILA_BOSS_52h" || oldHero.Health > 25) return;
            oldHero.HeroPower.ActivatedTrigger?.Remove();
            owner.AddHeroAndPower(Cards.FromId("GILA_BOSS_52h2"), null, new EntityData {
                [GameTag.ZONE] = (int)Zone.PLAY,
                [GameTag.ARMOR] = 15
            });
            HeroSwapRules.RebindAuras(owner, oldHero, owner.Hero);
            owner.Game[GameTag.MISSION_EVENT] = 101;
            foreach (var card in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(card));
            foreach (var card in owner.DeckZone.ToArray()) owner.SetasideZone.Add(owner.DeckZone.Remove(card));
            foreach (var (card, count) in BeastlyPeteDeck)
                for (int copy = 0; copy < count; copy++)
                    Entity.FromCard(owner, Cards.FromId(card), zone: owner.DeckZone);
            owner.DeckZone.Shuffle();
            for (int draw = 0; draw < 6; draw++) Generic.Draw(owner);
        }
    }
}
