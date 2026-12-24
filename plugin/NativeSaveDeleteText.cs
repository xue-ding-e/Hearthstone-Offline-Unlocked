using System;
using System.Globalization;

// Save deletion on the startup picker and in-game Change Profile (owner-approved): copy and test-control ids. Pure text, so test-control checks it on the Mac.
internal static class NativeSaveDeleteText
{
    internal const string ManageId = "save.manage", ManageLabel = "Manage", DoneLabel = "Done", RowPrefix = "save.delete:";
    // In-game manage mode: the save open now is listed, disabled, under its own id; it is never a save.delete row.
    internal const string CurrentRowPrefix = "save.current:", CurrentSuffix = " (current)";
    internal const string DismissId = "save.dismiss";
    internal const string PopupId = "SOLOSTONE_SAVE_DELETE", Header = "DELETE SAVE", ConfirmLabel = "DELETE", CancelLabel = "CANCEL";
    internal const string ConfirmId = "save.delete.confirm", CancelId = "save.delete.cancel";
    internal const string ErrorPopupId = "SOLOSTONE_SAVE_ERROR", ErrorBackId = "save.error.back";
    // The startup notice (a fallback to the picker, an unfinished last start) is its own popup: tools may dismiss it without ever touching
    // a real save error above.
    internal const string NoticePopupId = "SOLOSTONE_STARTUP_NOTICE", NoticeBackId = "save.notice.back";
    // Touch has no hover, so a manage-mode row carries this mark in red. U+00D7 (Latin-1) over U+2715: the HS fonts may lack the
    // latter; plain "X" is the fallback if a live screenshot shows this one missing. The only place that names the glyph.
    internal const string DeleteMark = "×";

    internal static string RowId(string slotId) => RowPrefix + slotId;
    internal static string MarkedLabel(string name) => DeleteMark + "  " + name;
    internal static string CurrentRowId(string slotId) => CurrentRowPrefix + slotId;
    internal static string CurrentLabel(string name) => LocalUiText.Format("save.current", "{0}" + CurrentSuffix, name);

    internal static string DialogButtonId(string popupId, string button) =>
        popupId == PopupId ? button == "confirm" ? ConfirmId : button == "cancel" ? CancelId : null
        : popupId == ErrorPopupId && button == "cancel" ? ErrorBackId
        : popupId == NoticePopupId && button == "cancel" ? NoticeBackId : null;

    // The save's own name is player text: the test-control denylist reads a dialog's header only, never this body.
    internal static string Body(string name, string createdUtc, bool readable, bool sandbox, string rank, int gold, bool unlimitedGold, int decks)
    {
        string date = DateTime.TryParse(createdUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime when)
            ? when.ToString(LocalUiText.Get("save.delete.date", "d MMM yyyy"), CultureInfo.InvariantCulture)
            : LocalUiText.Get("save.delete.unknown-date", "unknown date");
        if (!readable)
            return LocalUiText.Format("save.delete.unreadable",
                "Delete \"{0}\"?\nCreated {1}\nDetails unavailable: this save's files could not be read.\nIt leaves the save list and cannot be restored from the game.",
                name, date);

        string kind = sandbox ? LocalUiText.Get("save.delete.sandbox", "Sandbox") : LocalUiText.Get("save.delete.regular", "Real");
        string balance = unlimitedGold ? LocalUiText.Get("save.delete.unlimited", "unlimited") : gold.ToString("N0", CultureInfo.InvariantCulture);
        string count = decks == 1 ? LocalUiText.Format("save.delete.deck", "{0} deck", decks)
            : LocalUiText.Format("save.delete.decks", "{0} decks", decks);
        return LocalUiText.Format("save.delete.body",
            "Delete \"{0}\"?\nCreated {1} · {2} save\nRank {3} · {4} gold · {5}\nIt leaves the save list and cannot be restored from the game.",
            name, date, kind, Rank(rank), balance, count);
    }

    private static string Rank(string rank)
    {
        if (string.IsNullOrEmpty(rank)) return rank;
        int space = rank.IndexOf(' ');
        string league = space < 0 ? rank : rank.Substring(0, space);
        return LocalUiText.Get("save.rank." + league, league) + rank.Substring(league.Length);
    }

    internal static string Failure(string outcome)
    {
        string message = LocalUiText.Get("save.delete." + outcome, null);
        if (message != null && outcome.StartsWith("refused-", StringComparison.Ordinal)) return message;
        string reason = outcome != null && outcome.StartsWith("failed:", StringComparison.Ordinal) ? outcome.Substring(7) : outcome;
        return LocalUiText.Format("save.delete.failed", "The save could not be deleted: {0}", reason);
    }
}
