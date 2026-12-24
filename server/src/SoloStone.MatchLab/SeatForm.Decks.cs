using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.MatchLab;

internal sealed partial class SeatForm
{
    private void ExchangeDeck(bool paste)
    {
        if (Mode == null || !CanEdit()) return;
        try
        {
            if (paste)
            {
                var decoded = DeckCodes.Decode(Mode.Value, Clipboard.GetText());
                Workshop(decoded);
            }
            else if (deck.SelectedItem is DeckItem selected)
            {
                Clipboard.SetText(DeckCodes.Share(Mode.Value, selected.Deck));
                Note("已复制完整套牌和代码，可以在收藏界面新建套牌。");
            }
        }
        catch (MatchException e)
        {
            Note(e.Code switch
            {
                "invalid_deck_code" => "请先复制炉石套牌代码或包含代码的完整列表。",
                "deck_code_format" => "代码与当前对战模式不符，请切换模式再粘贴。",
                "unknown_deck_code_card" or "unsupported_card" or "card_not_in_format" => "此版本不支持套牌中的部分卡牌。原套牌未改变。",
                _ => ErrorText(e.Code)
            });
        }
        catch (System.Runtime.InteropServices.ExternalException) { Note("剪贴板暂不可用，请重试。"); }
    }

    private bool CanEdit()
    {
        if (currentList == null || Mode == null || !editorCatalog.Supported.Contains(Mode.Ruleset)) return false;
        var pin = editorCatalog.Identity(Mode.Value);
        return currentList.EngineBuild == pin.EngineBuild && currentList.CardDataVersion == pin.CardDataVersion;
    }

    private void LoadLibrary(string? selected)
    {
        if (currentList == null || client == null || Mode == null) return;
        library.Clear();
        deck.Items.Clear();
        foreach (var item in currentList.Decks)
        {
            var row = new DeckItem(item);
            library.Add(item.Id, row);
            deck.Items.Add(row);
        }
        int count = 0;
        if (CanEdit() && !Drafting)
        {
            foreach (var item in custom.Read(Mode.Ruleset, Note).Where(row => row.Complete))
            {
                try
                {
                    var player = DeckDraftEditor.Player(item.Deck);
                    editorCatalog.ValidateDeck(Mode.Value, player);
                    editorCatalog.CheckBans(Mode.Value, currentList.Room?.Rules ?? currentList.PlatformRules ?? client.Hello.PlatformRules, player);
                    deck.Items.Insert(count++, new DeckItem(item.Deck));
                }
                catch (MatchException) { } // Retain a deck on disk when this room or build cannot admit it.
            }
        }
        deck.SelectedItem = deck.Items.Cast<DeckItem>().FirstOrDefault(item => item.Deck.Id == selected);
        if (deck.SelectedItem == null && deck.Items.Count > 0)
            deck.SelectedIndex = joining && count == 0 && deck.Items.Count > 1 ? 1 : 0;
        pool.Text = $"{Mode.Ruleset}   ·   {currentList.Decks.Count} 套预设    {count} 套自组";
        if (!CanEdit()) pool.Text += "    本机规则包与主机不同，仅用主机预设";
        RefreshButtons();
    }

    private void Workshop(PresetDto? basis)
    {
        if (composing || client == null || currentList == null || !CanEdit() || Drafting || Mode == null) return;
        composing = true;
        var originalMode = Mode;
        try
        {
            var limits = joining ? currentList.Room?.Rules ?? currentList.PlatformRules ?? client.Hello.PlatformRules
                : invitation?.Rules ?? RoomPolicy.Normalize(editor.Read(), currentList.PlatformRules ?? client.Hello.PlatformRules);
            editorCatalog.ValidateBans(Mode.Value, limits);
            using var workshop = new DeckWorkshop(editorCatalog, Mode.Value, limits, custom, basis);
            workshop.ShowDialog(this);
            if (!IsDisposed && originalMode == Mode && saved == null)
            {
                string? id = workshop.Result?.Id ?? (deck.SelectedItem as DeckItem)?.Deck.Id;
                LoadLibrary(id);
                if (workshop.Result != null && (deck.SelectedItem as DeckItem)?.Deck.Id != id)
                    Note("套牌已保存，当前房间的规则不允许使用。");
            }
        }
        catch (MatchException error) { Note(ErrorText(error.Code)); }
        finally { composing = false; RefreshButtons(); }
    }
}
