using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-weapons")]
    internal static void VerifyWildWeapons()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { GorehowlAttacks, HaunterDurability, ObsidianShardCost, HeroPowerEnhancers })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void GorehowlAttacks()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "EX1_411" },
            p2Board: new[] { "CS2_182" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var yeti = enemy.BoardZone.Single();
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "EX1_411"));
        var weapon = player.Hero.Weapon;
        Check(game.Process(HeroAttackTask.Any(player, yeti)) && yeti.Zone == enemy.GraveyardZone &&
            weapon.AttackDamage == 6 && weapon.Durability == 1 && HasAttachment(weapon, "EX1_411e2"),
            "Gorehowl spends one Attack when it kills a minion");
        Check(game.IdEntityDic.Values.OfType<Enchantment>().Any(effect => effect.Card.Id == "EX1_411e" && effect.Target == weapon) &&
            !HasAttachment(weapon, "EX1_411e"), "the transient no-durability attachment retires after the swing");
        Check(game.Process(EndTurnTask.Any(player)) && game.Process(EndTurnTask.Any(enemy)), "refresh the attacking hero");
        Check(game.Process(HeroAttackTask.Any(player, enemy.Hero)) && enemy.Hero.Damage == 6 &&
            player.Hero.Weapon == null && weapon.Zone == player.GraveyardZone,
            "Gorehowl spends its last Durability on a hero attack");
        Console.WriteLine("PASS M7 mechanic EX1_411 EX1_411e EX1_411e2: minion and hero swings, separate Attack and Durability spends, and temporary attachment");
    }

    private static void HaunterDurability()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "CS2_112", "ICC_240" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "CS2_112"));
        var weapon = player.Hero.Weapon;
        Check(weapon.AttackDamage == 5 && weapon.Durability == 2, "Arcanite Reaper equips with its five Attack and two Durability");
        var ghost = (Minion)player.HandZone.Single(card => card.Card.Id == "ICC_240");
        PlayCard(game, player, ghost);
        Check(game.Process(HeroAttackTask.Any(player, enemy.Hero)) && enemy.Hero.Damage == 5 && weapon.Durability == 2,
            "Runeforge Haunter protects the equipped weapon during the owner's swing");
        ghost.Silence();
        game.AuraUpdate();
        Check(game.Process(EndTurnTask.Any(player)) && game.Process(EndTurnTask.Any(enemy)), "refresh the attacking hero after Silence");
        Check(game.Process(HeroAttackTask.Any(player, enemy.Hero)) && enemy.Hero.Damage == 10 && weapon.Durability == 1,
            "silencing the ghost lets the next Arcanite Reaper attack spend Durability");
        Console.WriteLine("PASS M7 mechanic CS2_112 ICC_240 ICC_240e: exact weapon, protected swing and durability spend after Silence");
    }

    private static void ObsidianShardCost()
    {
        foreach (string hero in new[] { "GILA_500h3", "HERO_03" })
            CheckObsidianShardCost(hero);
        Console.WriteLine("PASS M7 mechanic UNG_061: Neutral and Rogue controls, off-class hand-entry discount, and exact weapon");
    }

    private static void CheckObsidianShardCost(string hero)
    {
        var game = HeroFight(hero, p1Hand: new[] { "UNG_061", "CS2_231", "GIL_827" }, wildPool: true);
        var player = game.Player1;
        var shard = player.HandZone.Single(card => card.Card.Id == "UNG_061");
        Check(shard.Cost == 4, "Shard starts at four");
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "CS2_231"));
        Check(shard.Cost == 4, "a Neutral play does not discount Shard");
        var beforeFox = player.HandZone.Select(card => card.Card.Id).ToList();
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "GIL_827"));
        int afterFox = shard.Cost;
        var foxAdded = player.HandZone.Single(card => !beforeFox.Contains(card.Card.Id));
        // #481 shifted the seeded pick: a printing whose primary class is the INVALID sentinel (multi-class) or that
        // also lists Rogue is not an off-class hand entry, so it correctly leaves Shard at four; a pick whose class
        // list has no Rogue discounts it. The follow-up below proves the entry-discount rule itself either way.
        bool offClassEntry = foxAdded.Card.Class != CardClass.INVALID
            && !SabberStoneCore.Actions.CardClassRules.IsAllowedInDeck(foxAdded.Card, CardClass.ROGUE);
        Check(afterFox == (offClassEntry ? 3 : 4),
            "Blink Fox's off-class card discounts Shard when it enters hand");
        var foreign = PlayToHand(player, "CS2_008");
        game.AuraUpdate();
        Check(shard.Cost == afterFox - 1, "an off-class card discounts Shard as soon as it enters hand");
        PlayCard(game, player, foreign, player.Opponent.Hero);
        Check(shard.Cost == afterFox - 1, "playing the added card does not discount it a second time");
        PlayCard(game, player, shard);
        Check(player.Hero.Weapon?.Id == shard.Id && player.Hero.Weapon.AttackDamage == 3 && player.Hero.Weapon.Durability == 3,
            "the discounted Shard equips as the authored 3/3");
    }

    private static void HeroPowerEnhancers()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_561" }, wildPool: true);
        var player = game.Player1;
        UseHeroPower(game, player);
        Check(player.Hero.HeroPower.IsExhausted && player.BoardZone.Count(card => card.Card.Id == "GILA_400t") == 1,
            "Shaw uses the power once before Pixie");
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "GIL_561"));
        Check(!player.Hero.HeroPower.IsExhausted, "Pixie refreshes the same Hero Power");
        UseHeroPower(game, player);
        Check(player.Hero.HeroPower.IsExhausted && player.BoardZone.Count(card => card.Card.Id == "GILA_400t") == 2,
            "the refreshed power produces exactly one additional Bloodhound");
        Console.WriteLine("PASS M7 mechanic GIL_561: refreshed Hero Power is legally usable again and exhausts again");

        foreach (int count in new[] { 0, 1, 2 })
        {
            var hunterGame = HeroFight("GILA_400h", startingBoard: Enumerable.Repeat("GIL_646", count).ToArray(),
                p2Board: new[] { "CS2_182" }, wildPool: true);
            var hunter = hunterGame.Player1;
            hunter.Hero.HeroPower = (HeroPower)Entity.FromCard(hunter, Cards.FromId("DS1h_292"));
            GiveMana(hunter);
            var legal = hunter.Options().Where(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER).ToArray();
            Check(legal.Length == 1 && legal[0].Target == null, "Steady Shot is an untargeted legal power");
            UseHeroPower(hunterGame, hunter);
            Check(hunter.Opponent.Hero.Damage == (2 << count) && hunter.Opponent.BoardZone.Single().Damage == 0,
                "each Automaton doubles Steady Shot and only the enemy hero is damaged");
        }
        Console.WriteLine("PASS M7 mechanic GIL_646 DS1h_292: untargeted opposing damage and stacking Hero Power doubles");
    }
}
