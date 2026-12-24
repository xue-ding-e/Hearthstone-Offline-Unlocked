using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

internal sealed partial class SeatForm
{
    private bool Locked(DraftStateDto draft) => saved?.Seat == 1 ? draft.LockedA : draft.LockedB;
    private string Picked(DraftStateDto draft) => draft.Picks[2 - saved!.Seat];

    private void ShowDraft(DraftStateDto draft)
    {
        buildAfterPick.Visible = draft.Phase == "building";
        if (draft.Phase == "waiting_for_players") { status.Text = "房间已创建，等待对方加入"; return; }
        string NameOf(string id) => draft.HeroDraft ? Hero(id)
            : library.TryGetValue(id, out var row) ? row.ToString() : id;
        board.Visible = false;
        play.Controls.OfType<TableLayoutPanel>().Single().Visible = true;
        tabs.SelectedTab = play;
        bans.Text = "已禁用   " + string.Join("   /   ", draft.Bans.Select(NameOf));
        picks.Text = "已选择   " + string.Join("   /   ", draft.Picks.Select((id, i) => Seat(2 - i) + "  " + NameOf(id)));
        if (draft.Phase == "building")
        {
            ShowBuildChoices(draft, (choice.SelectedItem as DeckItem)?.Deck.Id);
            return;
        }
        string step = draft.Phase == "ban" ? "禁用" : "选择";
        string target = draft.HeroDraft ? "一个职业" : "一套牌";
        status.Text = draft.Phase == "ready" ? "准备发牌" : draft.HeroDraft ? "职业禁选" : "套牌禁选";
        draftLabel.Text = draft.Phase == "ready" ? "已锁定，正在发牌" :
            $"第 {draft.Revision + 1} / 4 步    由 {Seat(draft.ActiveSeat)} {step}{target}";
        instruction.Text = "双方各自禁用" + target + "，再按 B、A 的顺序选择。" +
            (draft.HeroDraft ? "选定职业后，双方各自提交套牌。" : "选定后自动发牌。");
        move.Text = "确认" + step;
        choice.Enabled = true;
        choice.Items.Clear();
        foreach (var id in draft.Available) choice.Items.Add(new DraftChoice(id, NameOf(id)));
        if (choice.Items.Count > 0) choice.SelectedIndex = 0;
    }

    private void ShowBuildChoices(DraftStateDto draft, string? select)
    {
        if (client?.Room == null || Mode == null) return;
        string hero = Picked(draft);
        bool locked = Locked(draft);
        status.Text = locked ? "已锁定，等待另一方" : "选择或组建你的套牌";
        draftLabel.Text = $"所选职业    {Hero(hero)}     A {(draft.LockedA ? "已锁定" : "组牌中")}    B {(draft.LockedB ? "已锁定" : "组牌中")}";
        instruction.Text = "锁定后不可更换套牌。对方只能看到你的职业和锁定状态。";
        move.Text = "锁定套牌";
        choice.Items.Clear();
        choice.Enabled = !locked;
        foreach (string id in draft.Available)
            if (library.TryGetValue(id, out var preset) && preset.Deck.HeroId == hero) choice.Items.Add(preset);
        if (CanEdit())
        {
            foreach (var stored in custom.Read(Mode.Ruleset, Note).Where(s => s.Complete && s.Deck.HeroId == hero))
            {
                try
                {
                    var player = DeckDraftEditor.Player(stored.Deck);
                    editorCatalog.ValidateDeck(Mode.Value, player);
                    editorCatalog.CheckBans(Mode.Value, client.Room.Rules, player);
                    choice.Items.Add(new DeckItem(stored.Deck));
                }
                catch (MatchException) { }
            }
        }
        choice.SelectedItem = choice.Items.Cast<DeckItem>().FirstOrDefault(row => row.Deck.Id == select);
        if (choice.SelectedIndex < 0 && choice.Items.Count > 0) choice.SelectedIndex = 0;
        if (choice.Items.Count == 0) instruction.Text = CanEdit()
            ? "本职业没有可用套牌，请点击「按所选职业组牌」。"
            : "本机缺少匹配的规则包，无法在此版本自组牌。";
        RefreshButtons();
    }

    private void BuildForPickedHero()
    {
        if (client?.Draft is not { Phase: "building" } draft || client.Room == null || Mode == null || Locked(draft)) return;
        var room = client.Room;
        try
        {
            using var workshop = new DeckWorkshop(editorCatalog, Mode.Value, room.Rules, custom, lockedHero: Picked(draft));
            workshop.ShowDialog(this);
            if (client?.Room?.MatchId == room.MatchId && client.Draft is { Phase: "building" } latest && !Locked(latest))
                ShowBuildChoices(latest, workshop.Result?.Id);
        }
        catch (MatchException error) { Note(ErrorText(error.Code)); }
    }
}
