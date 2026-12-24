using System;
using System.Collections.Generic;
using System.Linq;
using PegasusShared;

// Retired templates have no live event schedule. Read their installed DBF records directly
// so localization, pack artwork and card identities follow the same client as the picker.
internal static class NativeClassicRecipes
{
    private static Dictionary<TAG_CLASS, List<CollectionManager.TemplateDeck>> byClass;

    internal static List<CollectionManager.TemplateDeck> ForClass(TAG_CLASS heroClass)
    {
        if (!ClassicCompatibility.Enabled || !ClassicCompatibility.Recipes || LocalDecks.ClassicCards.Value.Length == 0) return new List<CollectionManager.TemplateDeck>();
        if (byClass == null) {
            try { byClass = Load(); }
            catch (Exception error) when (!(error is OutOfMemoryException)) {
                ClassicCompatibility.Recipes = false;
                UnityEngine.Debug.LogWarning("Classic recipes unavailable: " + error.Message);
                return new List<CollectionManager.TemplateDeck>();
            }
        }
        return byClass.TryGetValue(heroClass, out var templates)
            ? new List<CollectionManager.TemplateDeck>(templates) : new List<CollectionManager.TemplateDeck>();
    }

    private static Dictionary<TAG_CLASS, List<CollectionManager.TemplateDeck>> Load()
    {
        var result = new List<CollectionManager.TemplateDeck>();
        foreach (var row in GameDbf.DeckTemplate.GetRecords().Where(row => row.ID < NativeShopDecks.FirstId && (int)row.FormatType == (int)FormatType.FT_CLASSIC)
            .OrderBy(row => row.SortOrder).ThenBy(row => row.ID))
        {
            var deck = GameDbf.Deck.GetRecord(row.DeckId);
            var template = new CollectionManager.TemplateDeck {
                m_id = row.DeckId, m_deckTemplateId = row.ID, m_sortOrder = row.SortOrder,
                m_class = (TAG_CLASS)row.ClassId, m_formatType = FormatType.FT_CLASSIC,
                m_title = deck.Name, m_description = deck.Description, m_displayTexture = row.DisplayTexture
            };
            var seen = new HashSet<int>();
            for (int id = deck.TopCardId; id != 0;)
            {
                if (!seen.Add(id)) throw new InvalidOperationException("Cycle in Classic template " + row.ID);
                var cardRow = GameDbf.DeckCard.GetRecord(id);
                string card = cardRow.CardRecord.NoteMiniGuid;
                if (!LocalDecks.IsLegalClassicCard(card))
                    throw new InvalidOperationException("Unknown Classic template card " + card + " in " + row.ID);
                template.m_cardIds.TryGetValue(card, out int copies);
                template.m_cardIds[card] = copies + 1;
                id = cardRow.NextCard;
            }
            string hero = LocalDecks.ClassicHeroes.Single(h => (int)LocalDecks.HeroClass(h) == row.ClassId);
            LocalDecks.ClassicDraft(template.m_title, hero, Cards(template), null, true);
            result.Add(template);
        }
        var groups = result.GroupBy(t => t.m_class).ToDictionary(g => g.Key, g => g.ToList());
        if (groups.Count != 9 || groups.Values.Any(list => list.Count != 3))
            throw new InvalidOperationException("Incomplete installed Classic deck template catalog.");
        return groups;
    }

    private static string[] Cards(CollectionManager.TemplateDeck template) =>
        template.m_cardIds.SelectMany(row => Enumerable.Repeat(row.Key, row.Value)).ToArray();

    internal static LocalCustomDeck Save(LocalProfile profile, long id, CollectionManager.TemplateDeck template)
    {
        var draft = profile.GetDraft(id);
        if (draft == null || draft.Format != LocalProfile.ClassicFormat || draft.Cards.Count != 0
            || !ForClass((TAG_CLASS)LocalDecks.HeroClass(draft.Hero)).Contains(template))
            throw new InvalidOperationException("Classic recipe requires a new matching Classic deck.");
        draft.Cards = Cards(template).ToList();
        LocalCrafting.AssignOwnedPremiums(draft, profile.OwnedCount, true);
        profile.SavePremiumDraft(id, template.m_title, draft.Hero, draft.CardEntries, draft.SortOrder);
        return profile.GetDraft(id);
    }
}
