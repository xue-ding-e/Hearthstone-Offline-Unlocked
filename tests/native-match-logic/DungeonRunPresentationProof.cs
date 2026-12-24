using System;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class DungeonRunPresentationProof
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        Barnes();
        Fledgling();
        TwilightElder();
        ElementalGlows();
    }

    private static Game Match(string boss = "LOOTA_BOSS_12h", string deck = "CS2_182")
    {
        var game = new Game(new GameConfig { RandomSeed = 9, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = CardClass.SHAMAN, Player2HeroCard = Cards.FromId(boss), History = true, Logging = false,
            Player1Deck = Enumerable.Repeat(Cards.FromId(deck), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(), FormatType = FormatType.FT_WILD });
        game.StartGame();
        return game;
    }

    private static IPlayable InHand(Controller player, string id) => Entity.FromCard(player, Cards.FromId(id), zone: player.HandZone);

    private static void Play(Game game, IPlayable card, ICharacter target = null)
    {
        card.Controller.BaseMana = 10;
        card.Controller.UsedMana = 0;
        Check(game.Process(PlayCardTask.Any(card.Controller, card, target)), "play " + card.Card.Id);
    }

    private static void End(Game game) => Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn");

    private static void Barnes()
    {
        var game = Match("LOOTA_BOSS_17h", "EX1_162");
        var player = game.Player1;
        var boss = game.Player2;
        Entity.FromCard(player, Cards.FromId("CS2_182"), zone: player.BoardZone);
        int originalCount = player.DeckZone.Count;
        var barnes = InHand(player, "KAR_114");
        Play(game, barnes);
        var wolves = player.BoardZone.Where(minion => minion.Card.Id == "EX1_162").ToArray();
        Check(wolves.Length == 2 && wolves[0].Id != wolves[1].Id && player.DeckZone.Count == originalCount,
            "Jin'zo creates two deck copies and keeps the originals");
        foreach (var wolf in wolves)
        {
            var full = game.PowerHistory.Last.OfType<PowerHistoryFullEntity>().Single(row => row.Entity.Id == wolf.Id);
            Check(full.Entity.Name == "EX1_162" && full.Entity.Tags[GameTag.ZONE] == (int)Zone.PLAY
                && full.Entity.Tags[GameTag.HEALTH] == 1 && full.Entity.Tags[GameTag.ZONE_POSITION] == wolf.ZonePosition + 1,
                "Barnes copy creation carries its realized health and distinct board position");
        }
        End(game);
        Play(game, InHand(boss, "EX1_085"), wolves[1]);
        Check(wolves[1].Zone == boss.BoardZone && wolves[0].Zone == player.BoardZone
            && !game.PowerHistory.Last.OfType<PowerHistoryFullEntity>().Any(row => row.Entity.Id == wolves[1].Id),
            "Mind Control Tech transfers the original second copy without recreating it");
        End(game);
        Console.WriteLine("PASS #480 engine: doubled Barnes creations, second wolf stolen, next turn");
    }

    private static void Fledgling()
    {
        var game = Match("LOOTA_BOSS_31h");
        End(game);
        var boss = game.Player2;
        var fledgling = (Minion)InHand(boss, "UNG_075");
        Play(game, fledgling);
        Check(game.Process(MinionAttackTask.Any(boss, fledgling, game.Player1.Hero)), "Candlebeard's Fledgling attacks using Charge");
        var choice = boss.Choice;
        Check(choice?.ChoiceAction == ChoiceAction.ADAPT && choice.Choices.Count == 3, "attack offers three adaptations");
        var option = game.IdEntityDic[choice.Choices[0]];
        Check(game.Process(ChooseTask.Pick(boss, option.Id)) && boss.Choice == null && option.Zone == boss.GraveyardZone,
            "Adapt resolves and puts the selected option in the graveyard");
        Check(fledgling.AppliedEnchantments?.Count > 0, "the adaptation applies to Fledgling");
        End(game);
        Console.WriteLine("PASS #485 engine: Candlebeard Fledgling attack, Adapt answer, graveyard and turn handoff");
    }

    private static void TwilightElder()
    {
        var game = Match();
        var player = game.Player1;
        var emperor = InHand(player, "OG_131");
        Check(!PoweredUp.IsMet(emperor) && !player.SeenCthun, "glow evaluation does not create a C'Thun proxy");
        Play(game, InHand(player, "OG_281"));
        var elder = InHand(player, "OG_286");
        Play(game, elder);
        foreach (int bonus in new[] { 3, 4, 5 })
        {
            End(game);
            var ritual = game.PowerHistory.Last.OfType<PowerHistoryCthunRitual>().Single();
            Check(ritual.Source == elder.Id && game.IdEntityDic[player.ProxyCthun][GameTag.ATK] == 6 + bonus,
                "every Elder turn emits a ritual sourced at the Elder and applies its bonus");
            End(game);
            Check(PoweredUp.IsMet(emperor) == (bonus >= 4), "Twin Emperor activates at 10 Attack");
        }
        Play(game, emperor);
        Check(player.BoardZone.Count(card => card.Card.Id == "OG_131") == 2, "an empowered emperor summons its twin");
        Console.WriteLine("PASS #486/#487 engine: three Elder triggers, C'Thun at 9/10/11, Twin Emperor outcome");
    }

    private static void ElementalGlows()
    {
        var game = Match();
        var player = game.Player1;
        var sentinel = InHand(player, "UNG_208");
        var servant = InHand(player, "UNG_816");
        var blazecaller = InHand(player, "UNG_847");
        var tolimir = InHand(player, "UNG_211");
        var cards = new[] { sentinel, servant, blazecaller, tolimir };
        Play(game, InHand(player, "UNG_809"));
        Check(cards.All(card => !PoweredUp.IsMet(card)), "playing an Elemental today does not power yesterday's condition");
        End(game);
        End(game);
        Check(cards.All(PoweredUp.IsMet), "an Elemental last turn powers each held Battlecry");
        Play(game, blazecaller, game.Player2.Hero);
        Check(game.Player2.Hero.Damage == 5 && !PoweredUp.IsMet(blazecaller), "Blazecaller deals five and leaves hand glow");
        End(game);
        End(game);
        // Blazecaller itself was an Elemental, so the chain lasts for one more turn.
        Check(cards.Where(card => card != blazecaller).All(PoweredUp.IsMet), "another Elemental keeps the chain");
        End(game);
        End(game);
        Check(cards.All(card => !PoweredUp.IsMet(card)), "a turn without an Elemental clears the glow");
        Console.WriteLine("PASS #487 engine: last-turn Elemental condition, Blazecaller outcome, expiry");
    }
}
