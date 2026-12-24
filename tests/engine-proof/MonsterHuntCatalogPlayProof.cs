using System.Text.Json;
using System.Text.RegularExpressions;
using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class MonsterHuntCatalogPlayProof
{
    [GroupProof("monster-hunt-catalog-play")]
    internal static void Run()
    {
        using var content = JsonDocument.Parse(File.ReadAllText("data/runs/gil-v1.json"));
        var gil = content.RootElement;
        var bonus = gil.GetProperty("bonusChallenge");
        var ids = gil.GetProperty("classes").EnumerateArray().SelectMany(row => Strings(row.GetProperty("deck")))
            .Concat(gil.GetProperty("buckets").EnumerateArray().SelectMany(row => Strings(row.GetProperty("cards"))))
            .Concat(gil.GetProperty("bosses").EnumerateArray().SelectMany(row => DeckIds(row.GetProperty("deck"))))
            .Concat(DeckIds(bonus.GetProperty("playerDeck"))).Concat(DeckIds(bonus.GetProperty("bossDeck")))
            .Concat(Strings(bonus.GetProperty("playerHand")))
            .Concat(Strings(gil.GetProperty("extraCards")))
            .Concat(Strings(gil.GetProperty("treasures").GetProperty("active")))
            .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray();
        int played = 0, conditioned = 0;
        var failures = new List<string>();
        foreach (var id in ids)
        {
            var card = Cards.FromId(id);
            if (card.Type is not (CardType.MINION or CardType.SPELL or CardType.WEAPON or CardType.HERO or CardType.LOCATION))
                continue;
            if (StartOfGameRules.HasEffect(card)) continue;
            try
            {
                bool shared = HasOnlySharedMinionRules(card);
                var game = Fixture(card, shared);
                var source = game.Player1.HandZone.SingleOrDefault(c => c.Card.Id == id && c[GameTag.DISPLAYED_CREATOR] == 0);
                var task = source == null ? null : Play(game.Player1, source.Id);
                if (task == null)
                {
                    conditioned++;
                    Console.WriteLine("CONDITIONAL M7 play " + id +
                        (source == null ? ": identity changed before the opening action" : ": fixture has no legal play"));
                    continue;
                }
                var replay = Fixture(card, shared);
                Resolve(game, task);
                Resolve(replay, Play(replay.Player1, source.Id));
                Core2026Proof.Check(Canonical.State(game) == Canonical.State(replay), id + ": identical play and decisions produce identical state");
                if (shared) VerifySharedMinionRules((Minion)source);
                played++;
                Console.WriteLine("PASS M7 play " + id);
            }
            catch (Exception failure)
            {
                var message = id + ": " + failure.Message;
                failures.Add(message);
                Console.WriteLine("FAIL M7 play " + message);
            }
        }
        Core2026Proof.Check(failures.Count == 0, "Catalog failures: " + string.Join("; ", failures));
        Console.WriteLine($"PASS M7 playable catalog smoke: {played} resolved, {conditioned} require a tailored setup");
    }

    private static Game Fixture(Card card, bool shared)
    {
        var game = new Game(new GameConfig {
            Player1HeroCard = Cards.FromId("GILA_600h"), Player2HeroClass = CardClass.MAGE,
            Player1Deck = new[] { "CS2_182", "CS2_146", "EX1_556", "EX1_506", "CS2_023", "EX1_289", "CS2_106", "FP1_007" }
                .Where(id => id != card.Id).Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 14).ToList(),
            Player1StartingBoard = shared ? Array.Empty<string>() : new[] { "GILA_601", "FP1_007", "EX1_556" },
            Player2StartingBoard = shared ? new[] { "CS2_231" } : new[] { "CS2_182", "CS2_171" },
            Player1StartingHand = new[] { card.Id }, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, SkipCoin = true, RandomSeed = 17, History = true,
            FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild, EnableCorpses = true,
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player1.Hero.Damage = 4;
        game.Player2.Hero.Damage = 4;
        if (!shared)
        {
            game.Player1.BoardZone.Last().Damage = 1;
            game.Player2.BoardZone.First().Damage = 1;
        }
        return game;
    }

    private static PlayerTask Play(Controller player, int sourceId) =>
        player.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source.Id == sourceId)
            .OrderBy(t => t.Target is Minion ? 0 : 1).FirstOrDefault();

    private static void Resolve(Game game, PlayerTask task)
    {
        string id = task?.Source.Card.Id ?? "<missing>";
        Core2026Proof.Check(task != null && game.Process(task), id + " legal play accepted");
        for (int step = 0; step < 12; step++)
        {
            var chooser = game.Player1.Choice != null ? game.Player1 : game.Player2.Choice != null ? game.Player2 : null;
            if (chooser == null || game.State == State.COMPLETE) return;
            var decision = game.GetPendingDecisions().Single(d => d.ControllerId == chooser.Id);
            var options = chooser.Choice.Choices;
            int choice = chooser.Choice.ChoiceAction == ChoiceAction.REWIND ? game.Rewind.KeepEntityId : options[0];
            Core2026Proof.Check(game.TryAnswer(new DecisionAnswer(decision.Id, chooser.Id, new[] { choice }), out var error),
                id + " choice accepted: " + error);
        }
        throw new InvalidOperationException(id + " did not settle its choices");
    }

    private static bool HasOnlySharedMinionRules(Card card)
    {
        if (card.Type != CardType.MINION) return false;
        string text = Regex.Replace(card.Text ?? "", "<[^>]*>", "").Trim();
        return text.Length == 0 || Regex.IsMatch(text,
            @"^(?:(?:Taunt|Charge|Rush|Stealth|Windfury|Divine Shield)[. ,s]*)+$", RegexOptions.IgnoreCase);
    }

    private static void VerifySharedMinionRules(Minion minion)
    {
        var card = minion.Card;
        Core2026Proof.Check(minion.Zone == minion.Controller.BoardZone, card.Id + ": the played minion enters the board");
        Core2026Proof.Check(minion.AttackDamage == card.ATK && minion.Health == card.Health,
            card.Id + $": a vanilla or keyword-only minion enters with its printed stats ({minion.AttackDamage}/{minion.Health}, expected {card.ATK}/{card.Health})");
        Core2026Proof.Check(minion.HasTaunt == card.Taunt && minion.HasStealth == card.Stealth &&
            minion.HasDivineShield == card.DivineShield && minion.HasCharge == card.Charge && minion.IsRush == card.Rush &&
            minion.HasWindfury == card.Windfury,
            card.Id + ": the board exposes its printed keywords");
        if (minion.AttackDamage > 0)
        {
            var attacks = minion.Controller.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK &&
                t.Source.Id == minion.Id).ToArray();
            Core2026Proof.Check(attacks.Length > 0 == (card.Charge || card.Rush)
                && attacks.Any(t => t.Target is Hero) == card.Charge,
                card.Id + ": fresh play permits attacks only with Charge or Rush, and only Charge can attack the hero");
        }
        Console.WriteLine("PASS M7 shared " + card.Id);
    }

    private static IEnumerable<string> Strings(JsonElement array) => array.EnumerateArray().Select(row => row.GetString());
    private static IEnumerable<string> DeckIds(JsonElement array) => array.EnumerateArray().Select(row => row.GetProperty("id").GetString());
}
