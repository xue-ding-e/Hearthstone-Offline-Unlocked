using SoloStone.Server.Protocol;

namespace SoloStone.MatchLab;

internal static class LabStyle
{
    internal static readonly Color Ink = Color.FromArgb(25, 43, 61);
    internal static readonly Color Muted = Color.FromArgb(70, 88, 107);
    internal static readonly Color Paper = Color.FromArgb(245, 247, 250);
    internal static readonly Color A = Color.FromArgb(0, 102, 99);
    internal static readonly Color B = Color.FromArgb(68, 76, 161);

    internal static Button Button(string title, bool primary = false) => new()
    {
        Text = title, AutoSize = true, FlatStyle = FlatStyle.Flat,
        ForeColor = primary ? Color.White : Ink, BackColor = primary ? A : Color.White,
        FlatAppearance = { BorderSize = 1, BorderColor = primary ? A : Color.FromArgb(202, 213, 224) },
        Padding = new Padding(8, 3, 8, 3), Margin = new Padding(3),
        Cursor = Cursors.Hand, UseVisualStyleBackColor = false
    };

    internal static Label Label(string value, bool strong = false) => new()
    {
        AutoSize = true, Text = value, ForeColor = strong ? Ink : Muted, Anchor = AnchorStyles.Left,
        Font = new Font("Microsoft YaHei UI", strong ? 11 : 10, strong ? FontStyle.Bold : FontStyle.Regular),
        Margin = new Padding(4, 8, 5, 5), UseMnemonic = false
    };

    internal static ComboBox Combo(int width) => new() { Width = width, DropDownStyle = ComboBoxStyle.DropDownList,
        Anchor = AnchorStyles.Left, DropDownWidth = Math.Max(250, width) };

    internal static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top, WrapContents = true, Margin = Padding.Empty, Padding = new Padding(0, 2, 0, 2) };
        row.Controls.AddRange(items);
        return row;
    }

    internal static TableLayoutPanel Column(params Control[] controls)
    {
        var column = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true,
            ColumnCount = 1, RowCount = controls.Length, Padding = new Padding(12), Margin = Padding.Empty };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < controls.Length; i++)
        {
            bool fill = controls[i].Dock == DockStyle.Fill;
            column.RowStyles.Add(new RowStyle(fill ? SizeType.Percent : SizeType.AutoSize, fill ? 100 : 0));
            column.Controls.Add(controls[i], 0, i);
        }
        return column;
    }

    internal static string Seat(int seat) => seat == 1 ? "A" : seat == 2 ? "B" : "—";
    internal static string Hero(string id) => HeroNames.Chinese(id);

    internal static string Kind(ClientActionKind kind) => kind switch
    {
        ClientActionKind.PlayCard => "出牌", ClientActionKind.Attack => "攻击", ClientActionKind.HeroPower => "英雄技能",
        ClientActionKind.Choose => "选择", ClientActionKind.Trade => "交易", ClientActionKind.Prepare => "准备",
        ClientActionKind.ActivateLocation => "使用地标", ClientActionKind.ActivateOldGod => "激活",
        ClientActionKind.EndTurn => "结束回合", ClientActionKind.Concede => "认输",
        ClientActionKind.Mulligan => "换牌", _ => kind.ToString()
    };

    internal static string Unit(EntityViewDto card) =>
        $"{card.Name} #{card.EntityId}" + (card.MaxHealth > 0 ? $"  {card.Attack}/{card.Health}" : "") +
        (card.Taunt ? " 嘲讽" : "") + (card.DivineShield ? " 圣盾" : "");

    internal static string Side(SideDto side) =>
        $"{Seat(side.Seat)}    {side.DisplayName} · {Hero(side.Hero.CardId)}     生命 {side.Hero.Health} + {side.Hero.Armor} 护甲     法力 {side.Mana}/{side.MaxMana}     手牌 {side.HandCount}    牌库 {side.DeckCount}    奥秘 {side.SecretCount}";
}

internal sealed record ModeChoice(string Id, string Name, string Ruleset)
{
    internal SoloStone.Server.Core.MatchMode Value => Enum.GetValues<SoloStone.Server.Core.MatchMode>().Single(
        mode => System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(mode.ToString()) == Id);
    public override string ToString() => Name;
    public static readonly ModeChoice[] Modes =
    [
        new("standard_casual", "标准普通", SoloStone.Server.Core.RulesetIdentity.Standard),
        new("standard_ranked", "标准天梯", SoloStone.Server.Core.RulesetIdentity.Standard),
        new("wild_ranked", "狂野天梯", SoloStone.Server.Core.RulesetIdentity.Wild),
        new("classic_casual", "经典 2014", SoloStone.Server.Core.RulesetIdentity.Classic)
    ];
}

internal sealed record DeckItem(PresetDto Deck)
{
    public override string ToString() => (Guid.TryParseExact(Deck.Id, "N", out _) ? "★ " : "")
        + LabStyle.Hero(Deck.HeroId) + " · " + Deck.Name;
}
