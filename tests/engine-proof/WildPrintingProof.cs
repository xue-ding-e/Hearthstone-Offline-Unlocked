using System.Xml.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;

internal static class WildPrintingProof
{
    internal static void Run()
    {
        var knight = Cards.FromId("EX1_002");
        var hunter = Cards.FromId("EX1_005");
        Core2026Proof.Check(knight.Cost == 4 && knight.ATK == 4 && knight.Health == 4 && knight.IsRace(Race.UNDEAD),
            "Wild Black Knight is a 4-mana 4/4 Undead");
        Core2026Proof.Check(hunter.Cost == 4 && hunter.ATK == 4 && hunter.Health == 2, "Wild Big Game Hunter is a 4-mana 4/2");
        foreach (var card in new[] { knight, hunter })
        {
            var core = Cards.FromId("CORE_" + card.Id);
            Core2026Proof.Check(card[GameTag.TRADEABLE] == 1 && card.Text.Contains("<b>Tradeable</b>") && card.IsSameCardAs(core),
                card.Id + " shares the Core identity and has Tradeable in both rules and text");
        }
        Core2026Proof.Check(Cards.FromId("EX1_619").Cost == 2 && Cards.FromId("CS2_094").Cost == 3, "Wild Paladin spell costs");
        var hydrologist = Cards.FromId("UNG_011");
        Core2026Proof.Check(hydrologist.Cost == 2 && hydrologist.ATK == 2 && hydrologist.Health == 2 && hydrologist.IsRace(Race.MURLOC)
            && hydrologist.Text.Contains("and cast"), "Hydrologist is a 2/2 Murloc and casts its Secret");
        var light = Cards.FromId("OG_311");
        Core2026Proof.Check(light.Cost == 2 && light.Text.Contains("Paladin") && light.Text.Contains("+2/+2"), "A Light in the Darkness text");
        Core2026Proof.Check(Cards.FromId("EX1_382").IsRace(Race.DRAENEI), "Aldor Peacekeeper is Draenei");
        var bearshark = Cards.FromId("ICC_419");
        Core2026Proof.Check(bearshark.IsRace(Race.BEAST) && bearshark.IsRace(Race.UNDEAD), "Bearshark keeps both tribes");

        ShokkOffersAcidmaw();

        // Exercise the same compact/expand path as the installed Classic catalog.
        // Use the 2014 printed values so a Wild change cannot silently become an inherited Classic value.
        var classic = new XDocument(new XElement("ClassicCatalog",
            ClassicRow("VAN_EX1_002", 69805, 6, 4, 5),
            ClassicRow("VAN_EX1_005", 69807, 3, 4, 2),
            ClassicRow("VAN_EX1_619", 70057, 2),
            ClassicRow("VAN_CS2_094", 68367, 4)));
        var rows = CardLoader.LoadDefinitions(ClassicFactsOverlay.Expand(ClassicFactsOverlay.Create(classic).Root), overlay: true);
        Core2026Proof.Check(rows.Select(card => card.Cost).SequenceEqual(new[] { 6, 3, 2, 4 })
            && rows[0].ATK == 4 && rows[0].Health == 5 && rows[1].ATK == 4 && rows[1].Health == 2
            && rows.All(card => card[GameTag.TRADEABLE] == 0 && !card.IsRace(Race.UNDEAD)),
            "Classic prints keep 2014 costs, stats, tribes and keywords");
        Console.WriteLine("PASS Wild printings, Shokk's Acidmaw pool and Classic isolation");
    }

    private static void ShokkOffersAcidmaw()
    {
        for (int seed = 1; seed <= 128; seed++)
        {
            var game = DragonsProof.NewGame(CardClass.HUNTER, seed);
            var player = game.Player1;
            Core2026Proof.Play(game, player, "TLC_830t");
            PlayerDecisionProof.Answer(game, player.Choice.Choices[0]); // 8 Attack
            PlayerDecisionProof.Answer(game, player.Choice.Choices[0]); // 6 Attack
            var offer = DiscoverRealProof.Offers(game, player).SingleOrDefault(entity => entity.Card.Id == "AT_063");
            if (offer == null) continue;
            var card = offer.Card;
            Core2026Proof.Check(offer.Cost == 3 && card.ATK == 4 && card.Health == 2 && card.IsRace(Race.BEAST)
                && card.Text.Contains("enemy minion"), "Shokk offers the current Acidmaw");
            PlayerDecisionProof.Answer(game, offer.Id);
            Core2026Proof.Check(player.HandZone.Any(entity => entity.Id == offer.Id && entity.Cost == 2),
                "Shokk applies its discount after choosing Acidmaw");
            return;
        }
        throw new InvalidOperationException("Acidmaw never appeared in Shokk's Wild Discover offers across 128 seeds.");
    }

    private static XElement ClassicRow(string id, int dbf, int cost, int attack = 0, int health = 0) =>
        new XElement("Entity", new XAttribute("CardID", id), new XAttribute("ID", dbf),
            Tag(GameTag.CARD_SET, (int)CardSet.VANILLA), Tag(GameTag.COST, cost),
            Tag(GameTag.CARDTYPE, (int)(health == 0 ? CardType.SPELL : CardType.MINION)),
            Tag(GameTag.ATK, attack), Tag(GameTag.HEALTH, health));

    private static XElement Tag(GameTag tag, int value) =>
        new XElement("Tag", new XAttribute("enumID", (int)tag), new XAttribute("value", value));
}
