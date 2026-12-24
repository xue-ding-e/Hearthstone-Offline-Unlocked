using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

internal sealed partial class RoomEditor : UserControl
{
    private readonly CheckedListBox heroes = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly CheckedListBox decks = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly TextBox cards = new() { Dock = DockStyle.Top, PlaceholderText = "例如 CORE_CS2_029, CORE_CS2_024" };
    private readonly CheckBox draft = new() { AutoSize = true, Text = "开局前轮流禁选套牌（A 禁、B 禁、B 选、A 选）" };
    private readonly CheckBox heroDraft = new() { AutoSize = true, Text = "轮流禁选职业，选定后各自组牌" };
    private readonly Label policy = Label("平台限制由主机配置，房主仅可追加限制。");
    private sealed record HeroItem(string Id) { public override string ToString() => Hero(Id) + "  " + Id; }

    public RoomEditor()
    {
        Dock = DockStyle.Fill;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.Controls.Add(Label("禁用职业", true), 0, 0);
        grid.Controls.Add(Label("禁用预设套牌", true), 1, 0);
        grid.Controls.Add(heroes, 0, 1);
        grid.Controls.Add(decks, 1, 1);
        draft.CheckedChanged += (_, _) => { if (draft.Checked) heroDraft.Checked = false; };
        heroDraft.CheckedChanged += (_, _) => { if (heroDraft.Checked) draft.Checked = false; };
        Controls.Add(Column(policy, Row(draft), Row(heroDraft), Label("禁用卡牌 ID，用逗号或空格分隔", true), cards, grid));
    }

    public void SetChoices(IEnumerable<PresetDto> eligible, RoomRulesDto platform)
    {
        decks.Items.Clear();
        heroes.Items.Clear();
        var choices = eligible.ToArray();
        foreach (var d in choices) decks.Items.Add(new DeckItem(d));
        foreach (string id in choices.Select(x => x.HeroId).Distinct().Order()) heroes.Items.Add(new HeroItem(id));
        draft.Checked = platform.BanPick;
        heroDraft.Checked = platform.HeroBanPick;
        draft.Enabled = heroDraft.Enabled = !platform.NeedsDraft();
        policy.Text = $"平台已禁用 {platform.BannedCards?.Count ?? 0} 张卡、{platform.BannedHeroes?.Count ?? 0} 个职业、{platform.BannedDecks?.Count ?? 0} 套牌。可追加限制。";
    }

    internal bool DraftEnabled => draft.Checked || heroDraft.Checked;
    internal event EventHandler? DraftChanged
    {
        add { draft.CheckedChanged += value; heroDraft.CheckedChanged += value; }
        remove { draft.CheckedChanged -= value; heroDraft.CheckedChanged -= value; }
    }

    public RoomRulesDto Read() => new(cards.Text.Split([',', '，', ' ', '\t', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
        heroes.CheckedItems.Cast<HeroItem>().Select(h => h.Id).ToArray(),
        decks.CheckedItems.Cast<DeckItem>().Select(x => x.Deck.Id).ToArray(), draft.Checked, heroDraft.Checked);
}
