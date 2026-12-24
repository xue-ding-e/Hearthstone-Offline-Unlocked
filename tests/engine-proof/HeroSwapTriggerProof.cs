using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class HeroSwapTriggerProof
{
    /// <summary>"Your hero" triggers follow a hero replacement. Eyemaul's "after your hero attacks" trigger is subscribed to the hero
    /// entity; a hero card or Majordomo Executus puts a new hero in play that keeps the weapon, and the trigger used to stay on the old
    /// hero in the setaside zone, so attacking with the kept weapon summoned nothing.</summary>
    [GroupProof("hero-swap-triggers")]
    internal static void HeroSwapTriggers()
    {
        static (Game, Controller) Equipped()
        {
            var game = new Game(new GameConfig { StartPlayer = 1, RandomSeed = 73, Shuffle = false, SkipMulligan = true,
                History = true, Logging = false, FormatType = FormatType.FT_WILD, Player1HeroClass = CardClass.SHAMAN,
                Player2HeroClass = CardClass.MAGE,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
            game.StartGame();
            var player = game.CurrentPlayer;
            Play(game, player, "BE_349");
            return (game, player);
        }
        static int AttackFace(Game game, Controller player)
        {
            int before = player.BoardZone.Count;
            player.Hero.IsExhausted = false;
            Core2026Proof.Check(game.Process(HeroAttackTask.Any(player, player.Opponent.Hero)), "hero swap: hero attack accepted");
            return player.BoardZone.Count - before;
        }

        Core2026Proof.Check(Cards.FromId("GIL_504").Implemented && Cards.FromId("BRM_027").Implemented, "hero swap: cards implemented");

        var (played, owner) = Equipped();
        var oldHero = owner.Hero;
        Play(played, owner, "GIL_504"); // Hagatha the Witch: a hero card without a Battlecry choice
        Core2026Proof.Check(owner.Hero != oldHero && owner.Hero.Weapon?.Card.Id == "BE_349", "hero swap: a hero card keeps Eyemaul");
        Core2026Proof.Check(AttackFace(played, owner) == 2, "hero swap: Eyemaul summons after a hero card");

        var (deathrattle, dOwner) = Equipped();
        Kill(deathrattle, Summon(dOwner, "BRM_027")); // Majordomo Executus: ReplaceHeroTask
        Core2026Proof.Check(dOwner.Hero.Card.Id == "BRM_027h" && dOwner.Hero.Weapon?.Card.Id == "BE_349", "hero swap: Ragnaros keeps Eyemaul");
        Core2026Proof.Check(AttackFace(deathrattle, dOwner) == 2, "hero swap: Eyemaul summons after Majordomo Executus");

        // The moved trigger leaves the new hero with its weapon.
        var (replaced, rOwner) = Equipped();
        Play(replaced, rOwner, "GIL_504");
        Play(replaced, rOwner, "CS2_106"); // Fiery War Axe replaces Eyemaul
        Core2026Proof.Check(AttackFace(replaced, rOwner) == 0, "hero swap: the replaced Eyemaul's trigger leaves with it");
        Console.WriteLine("PASS hero swap keeps \"your hero\" triggers");
    }
}
