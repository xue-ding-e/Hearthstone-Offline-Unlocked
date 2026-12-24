using System;
using System.Collections.Generic;
using System.Linq;

public sealed partial class LocalProfile
{
    // Paste into the editor first. This method cannot write a profile. The user's ordinary Save action
    // owns the only commit and a discarded edit therefore leaves the stored deck untouched.
    internal LocalCustomDeck PreviewCodePaste(long id, DeckCodePlan plan)
    {
        var draft = GetDraft(id) ?? throw new InvalidOperationException("请先打开自己的套牌。");
        string format = plan.IsClassic ? ClassicFormat : plan.IsWild ? WildFormat : StandardFormat;
        if (draft.Hero != plan.Hero || (draft.Format ?? StandardFormat) != format)
            throw new InvalidOperationException("职业或模式不同，请返回收藏页新建套牌后粘贴。");
        if (plan.Dropped != 0 || plan.Cards.Count == 0)
            throw new InvalidOperationException("本版本无法完整导入这段代码，当前套牌保持不变。");
        draft.Sideboards = plan.Sideboards.Select(Copy).ToList();
        var parsed = LedgerDeck(draft.Name, draft.Hero, plan.Cards, draft.Sideboards, false, format);
        if (!LocalCardCatalog.WithinCopyLimits(parsed.CardIds)) throw new InvalidOperationException("同名卡超过上限。");
        draft.CardEntries = parsed.CardIds.Select(card => new LocalDeckCard { Id = card }).ToList();
        LocalCrafting.AssignOwnedPremiums(draft, DeckOwnedCount(data, profileOptions.AllCosmetics), true, profileOptions.PreferGoldenDecks);
        return draft;
    }

    // Deck-code import: a new personal deck with its cards, sideboards and name in ONE commit. It never grants a card
    // (unowned copies stay as missing slots) and never leaves an empty draft behind: a refused or failed commit changes nothing.
    public LocalCustomDeck CreateDraftFromCode(string name, string hero, IEnumerable<string> ids, IEnumerable<LocalSideboard> sideboards, bool classic = false) =>
        CreateDraftFromCode(name, hero, ids, sideboards, classic ? ClassicFormat : StandardFormat);

    public LocalCustomDeck CreateDraftFromCode(string name, string hero, IEnumerable<string> ids, IEnumerable<LocalSideboard> sideboards, string format)
    {
        if (format != ClassicFormat && format != StandardFormat && format != WildFormat) throw new ArgumentException("Unknown deck format.");
        var boards = (sideboards ?? Enumerable.Empty<LocalSideboard>()).Select(Copy).ToList();
        LocalDeck draft = LedgerDeck(name, hero, ids, boards, false, format);
        if (!LocalCardCatalog.WithinCopyLimits(draft.CardIds))
            throw new InvalidOperationException("Deck exceeds the playable copy limit across printings.");
        if (data.CustomDecks.Count >= MaximumCustomDecks) throw new InvalidOperationException(PersonalDeckLimitMessage);
        EnsureAllocatorAvailable(data.NextCustomDeckId);
        var next = Snapshot();
        long id = next.NextCustomDeckId;
        next.NextCustomDeckId = checked(id + 1);
        var created = new LocalCustomDeck { Id = id, SortOrder = id, Name = draft.Name, Hero = draft.Hero, Format = format,
            CardEntries = draft.CardIds.Select(card => new LocalDeckCard { Id = card }).ToList(), Sideboards = boards };
        LocalCrafting.AssignOwnedPremiums(created, DeckOwnedCount(next, profileOptions.AllCosmetics), true, profileOptions.PreferGoldenDecks); // best owned versions; no grants
        next.CustomDecks.Add(created);
        Commit(next);
        return GetDraft(id);
    }
}
