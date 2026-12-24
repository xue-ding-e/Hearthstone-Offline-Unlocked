using System.Linq;
using System;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

/// <summary>The Dalaran Heist test helpers: Hero Powers, passives cast at the start of a game, both sides' boards.</summary>
internal static class HK
{
    internal const string Yeti = "CS2_182";       // 4/5
    internal const string Wisp = "CS2_231";       // 1/1
    internal const string Raider = "CS2_168";     // Murloc 2/1
    internal const string Raptor = "CS2_172";     // Beast 3/2
    internal const string Fireball = "CS2_029";   // 6 damage
    internal const string Moonfire = "CS2_008";   // 1 damage
    internal const string Arcane = "CS2_025";     // Arcane Explosion: 1 damage to all enemy minions
    internal const string Bolt = "EX1_238";       // Lightning Bolt: 3 damage, Overload (1)
    internal const string Coin = "GAME_005";
    internal const string Archer = "CS2_189";     // Elven Archer: Battlecry: deal 1 damage
    internal const string Worgen = "EX1_010";     // Worgen Infiltrator 2/1 Stealth
    internal const string Wrath = "EX1_154";      // Choose One: 3 damage; or 1 damage and draw

    /// <summary>The player's Hero Power becomes <paramref name="id"/> (its trigger and aura switch on), ready to use.</summary>
    internal static HeroPower Power(Game game, Controller player, string id)
    {
        AdventureHeroPowers.Replace(player, player.Hero, H.Card(id));
        player.Hero.HeroPower.IsExhausted = false;
        game.AuraUpdate();
        return player.Hero.HeroPower;
    }

    /// <summary>The current player's Hero Power is <paramref name="id"/>; it is used (on <paramref name="target"/>).</summary>
    internal static void Use(Game game, string id, ICharacter target = null)
    {
        Power(game, game.CurrentPlayer, id);
        H.HeroPower(game, target);
    }

    /// <summary>A passive (or twist) as the adventure casts it at the start of a game: a new copy cast by the game.</summary>
    internal static void Passive(Game game, Controller player, string id)
    {
        var spell = (Spell)Entity.FromCard(player, H.Card(id), zone: player.SetasideZone);
        spell[GameTag.CREATOR] = game.Id;
        if (StartOfGameRules.HasEffect(spell.Card))
        {
            ApplyChosenPassive(spell);
            game.DeathProcessingAndAuraUpdate();
            return;
        }
        game.TaskQueue.StartEvent();
        Generic.CastSpell.Invoke(player, game, spell, null, 0);
        game.TaskQueue.EndEvent();
        game.DeathProcessingAndAuraUpdate();
    }

    // Let fixtures resolve a passive after arranging the board, through the engine's declared effect.
    private static readonly Action<IPlayable> ApplyChosenPassive = typeof(StartOfGameRules)
        .GetMethod("ApplyChosenPassive", BindingFlags.Static | BindingFlags.NonPublic).CreateDelegate<Action<IPlayable>>();

    /// <summary>Both players end a turn: back to the same player's next turn, Mana refilled.</summary>
    internal static void Round(Game game)
    {
        H.EndTurn(game);
        H.EndTurn(game);
        game.CurrentPlayer.UsedMana = 0;
    }

    internal static void Hurt(ICharacter character, int damage) => character.Damage += damage;

    internal static void SetDeck(Controller player, params string[] ids)
    {
        foreach (IPlayable card in player.DeckZone.ToArray()) player.DeckZone.Remove(card);
        foreach (string id in ids.Reverse()) H.Top(player, id);
    }

    internal static int OnBoard(Controller p, string id) => p.BoardZone.Count(m => m.Card.Id == id);
    internal static int InHand(Controller p, string id) => p.HandZone.Count(c => c.Card.Id == id);
    internal static int InDeck(Controller p, string id) => p.DeckZone.Count(c => c.Card.Id == id);
    internal static bool Has(IEntity e, string enchantment) => e.AppliedEnchantments?.Any(x => x.Card.Id == enchantment) == true;
}
