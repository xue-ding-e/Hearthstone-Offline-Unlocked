using System.Text.RegularExpressions;
using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;

namespace SoloStone.MatchLab;

// Every control refers to a single server option. Never form a cross product of targets and positions.
internal sealed partial class GameTable : UserControl
{
    private readonly Label turn = Label("等待开局", true);
    private readonly Label summary = Label("");
    private readonly Label enemy = Label("", true);
    private readonly Label ally = Label("", true);
    private readonly Label handTitle = Label("你的手牌", true);
    private readonly FlowLayoutPanel above = Row();
    private readonly FlowLayoutPanel below = Row();
    private readonly FlowLayoutPanel hand = Row();
    private readonly CheckBox all = new() { AutoSize = true, Text = "所有操作", Checked = true, Appearance = Appearance.Button };
    private readonly ListBox options = new() { Dock = DockStyle.Fill, IntegralHeight = false,
        HorizontalScrollbar = true, MinimumSize = new(80, 90) };
    private readonly Label details = Label("选择卡牌查看说明，再选择目标和位置。");
    private readonly Label stamp = Label("");
    private readonly Button apply = Button("确认操作", true);
    private readonly Button end = Button("结束回合");
    private readonly Button concede = Button("认输");
    private readonly ToolTip hints = new() { InitialDelay = 230, AutoPopDelay = 12000 };
    private readonly Dictionary<int, EntityViewDto> visible = [];
    private readonly Dictionary<int, CheckBox> swap = [];
    private StateSnapshotDto? state;
    private int filter;
    private bool busy = true;
    internal event Action<ClientActionDto>? Play;
    private sealed record ActionRow(LegalActionDto Action, string Title, string Detail)
    {
        public override string ToString() => Title;
    }

    public GameTable()
    {
        Dock = DockStyle.Fill;
        turn.ForeColor = A;
        above.BackColor = below.BackColor = Color.White;
        details.MaximumSize = new Size(755, 65);
        details.AutoEllipsis = true;
        details.Margin = new Padding(3);
        var grid = Column(Row(turn, summary), enemy, above, ally, below, handTitle, hand,
            Row(Label("可执行操作", true), all), options, details, Row(apply, end, concede), stamp);
        Controls.Add(grid);
        all.Click += (_, _) => Filter(0);
        options.SelectedIndexChanged += (_, _) =>
        {
            if (options.SelectedItem is ActionRow row) details.Text = row.Detail;
            UpdateButtons();
        };
        apply.Click += (_, _) => Confirm();
        end.Click += (_, _) => Perform(ClientActionKind.EndTurn);
        concede.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "确认结束这场对局并认输？", "认输", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes) Perform(ClientActionKind.Concede);
        };
        UpdateButtons();
    }

    private void Perform(ClientActionKind kind)
    {
        var selected = state?.LegalActions.FirstOrDefault(o => o.Kind == kind);
        if (!busy && selected != null) Play?.Invoke(selected.Intent());
    }

    private void Confirm()
    {
        if (busy || options.SelectedItem is not ActionRow row || state?.LegalActions.Contains(row.Action) != true) return;
        var input = row.Action.Intent();
        if (input.Kind == ClientActionKind.Mulligan)
            input = input with { MulliganEntityIds = swap.Where(p => p.Value.Checked).Select(p => p.Key).ToArray() };
        Play?.Invoke(input);
    }

    internal void SetBusy(bool value)
    {
        busy = value;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool Can(ClientActionKind kind) => !busy && state?.LegalActions.Any(o => o.Kind == kind) == true;
        apply.Enabled = !busy && options.SelectedItem != null;
        end.Enabled = Can(ClientActionKind.EndTurn);
        concede.Enabled = Can(ClientActionKind.Concede);
        apply.Text = Can(ClientActionKind.Mulligan) ? "确认换牌" : "确认操作";
    }

    private static string Explain(EntityViewDto card) => Unit(card) + "  ·  " + card.CardId + "   " +
        Regex.Replace(card.Text ?? "", "<[^>]*>", "").Replace("[x]", "").Replace("\\n", " ").Replace("\n", " ");

    private string Describe(int id)
    {
        if (id == 0) return "";
        if (!visible.TryGetValue(id, out var card)) return "#" + id;
        string side = card.ControllerSeat == state!.PlayerView!.Seat ? "我方" : "对方";
        return side + (card.Zone == "hero" ? "英雄 " : " ") + Unit(card);
    }

    private static void Empty(FlowLayoutPanel panel)
    {
        while (panel.Controls.Count > 0) panel.Controls[0].Dispose();
    }

    private void Add(FlowLayoutPanel panel, EntityViewDto card, bool replace)
    {
        visible[card.EntityId] = card;
        string text = (card.Zone is "hand" or "hero_power" ? $"{card.Cost} 费  " : "") + Unit(card);
        Control control;
        if (replace)
        {
            var check = new CheckBox { AutoSize = true, Text = text, Padding = new Padding(4, 3, 4, 3),
                UseMnemonic = false, BackColor = Color.White };
            swap[card.EntityId] = check;
            control = check;
        }
        else
        {
            bool selectable = state!.LegalActions.Any(a => a.SourceEntityId == card.EntityId);
            var button = Button(text, selectable);
            button.UseMnemonic = false;
            button.Click += (_, _) =>
            {
                if (selectable) Filter(card.EntityId);
                details.Text = Explain(card);
            };
            control = button;
        }
        hints.SetToolTip(control, Explain(card));
        panel.Controls.Add(control);
    }

    private void AddSide(FlowLayoutPanel panel, SideDto side, bool own)
    {
        Empty(panel);
        Add(panel, side.Hero, false);
        Add(panel, side.Power, false);
        if (side.Weapon != null) Add(panel, side.Weapon, false);
        foreach (var card in side.Board) Add(panel, card, false);
        if (own) foreach (var secret in state!.PlayerView!.Secrets) Add(panel, secret, false);
    }

    internal void Display(StateSnapshotDto snapshot)
    {
        if (snapshot.PlayerView is not PlayerViewDto view) return;
        SuspendLayout();
        var containers = new Control[] { Controls[0], above, below, hand };
        foreach (var panel in containers) panel.SuspendLayout();
        try
        {
            var saved = state?.MatchId == snapshot.MatchId && state.Version == snapshot.Version
                ? swap.Where(p => p.Value.Checked).Select(p => p.Key).ToHashSet() : [];
            state = snapshot;
            visible.Clear();
            hints.RemoveAll();
            bool changing = snapshot.LegalActions.Any(o => o.Kind == ClientActionKind.Mulligan);
            bool mine = view.Seat == snapshot.ActiveSeat;
            turn.Text = snapshot.Phase switch
            {
                "mulligan" => changing ? "选择要换掉的牌" : "换牌已确认，等待对方",
                "finished" => snapshot.WinnerSeat == null ? "平局" : view.Seat == snapshot.WinnerSeat ? "你赢了" : "对方获胜",
                "choice" => mine ? "请做出选择" : "对方正在选择",
                _ => mine ? "你的回合" : "对方的回合"
            };
            var reason = snapshot.EndReason switch { "disconnect" => "掉线判负", "concede" => "认输", "game_over" => "正常结束", _ => "" };
            summary.Text = $"第 {snapshot.Turn} 回合     局面 v{snapshot.Version}     牌序 #{snapshot.DeckProof?.Revision}   {reason}";
            enemy.Text = Side(view.Opponent);
            ally.Text = Side(view.Own);
            AddSide(above, view.Opponent, false);
            AddSide(below, view.Own, true);
            handTitle.Text = changing ? "勾选要替换的手牌，留空则全部保留" : "你的手牌";
            Empty(hand);
            swap.Clear();
            foreach (var card in view.Hand) Add(hand, card, changing && view.MulliganOffer.Contains(card.EntityId));
            foreach (int id in saved) if (swap.TryGetValue(id, out var choice)) choice.Checked = true;
            foreach (var card in view.Choices) visible[card.EntityId] = card;
            stamp.Text = "公共状态   " + snapshot.PublicHash.Substring(7, 16) + "…     事件 #" + snapshot.EventSequence;
            hints.SetToolTip(stamp, snapshot.PublicHash);
            Filter(0);
        }
        finally
        {
            foreach (var panel in containers.Reverse()) panel.ResumeLayout(true);
            ResumeLayout(true);
        }
    }

    private IReadOnlyList<ActionRow> actions = [];

    internal (SoloStone.MatchLink.SeatFrame View, LegalActionDto[] Moves) Project(bool allowInput)
    {
        var snapshot = state!;
        var view = snapshot.PlayerView!;
        var moves = new List<ActionRow>();
        if (allowInput)
        {
            moves.AddRange(actions);
            foreach (var kind in new[] { ClientActionKind.EndTurn, ClientActionKind.Concede })
                if (snapshot.LegalActions.FirstOrDefault(o => o.Kind == kind) is { } action)
                    moves.Add(new(action, Kind(kind), ""));
        }
        static string List(IEnumerable<EntityViewDto> items) => string.Join("    ", items.Select(Unit));
        var lines = new[] { Side(view.Opponent), "对方场上   " + List(view.Opponent.Board),
            Side(view.Own), "我方场上   " + List(view.Own.Board),
            "手牌   " + string.Join("    ", view.Hand.Select(c => c.Cost + "费 " + Unit(c))),
            "技能   " + Unit(view.Own.Power) + "   奥秘   " + List(view.Secrets) };
        var offers = view.MulliganOffer.Select(id => visible.TryGetValue(id, out var c) ? Unit(c) : "#" + id).ToArray();
        var frame = new SoloStone.MatchLink.SeatFrame(Guid.NewGuid(), Guid.Parse(snapshot.MatchId),
            view.Seat, snapshot.Version, turn.Text + "   " + summary.Text, lines, offers, moves.Select(r =>
                new SoloStone.MatchLink.SeatOption(r.Title, r.Detail, r.Action.Kind == ClientActionKind.Mulligan,
                    r.Action.Kind == ClientActionKind.Concede)).ToArray(), snapshot.DeckProof!);
        return (frame, moves.Select(r => r.Action).ToArray());
    }

    private void Filter(int id)
    {
        if (state?.PlayerView is not PlayerViewDto view) return;
        filter = id;
        all.Checked = id == 0;
        options.BeginUpdate();
        try
        {
            options.Items.Clear();
            details.Text = state.Phase == "finished" ? "对局已结束。双方可返回大厅再开一局。" : "等待对方操作。";
            int index = 0;
            foreach (var action in state.LegalActions)
            {
                if (action.Kind is ClientActionKind.EndTurn or ClientActionKind.Concede) continue;
                if (filter != 0 && action.SourceEntityId != filter) continue;
                string label = Kind(action.Kind);
                string help = "";
                if (action.Kind == ClientActionKind.Choose && index < view.Choices.Count)
                {
                    var offered = view.Choices[index++];
                    label += "   " + Unit(offered);
                    help = Explain(offered);
                }
                else if (action.Kind == ClientActionKind.Mulligan)
                {
                    label = "确认换牌，保留所有未勾选的牌";
                    help = "双方分别提交换牌，先提交的一方需要等待另一方。";
                }
                else
                {
                    label += "   " + Describe(action.SourceEntityId);
                    if (action.TargetEntityId != 0) label += "   →   " + Describe(action.TargetEntityId);
                    if (action.Kind == ClientActionKind.PlayCard && (action.Position != 0 ||
                        state.LegalActions.Any(x => x.SourceEntityId == action.SourceEntityId && x.Position > 0)))
                        label += "    位置 " + (action.Position + 1);
                    if (action.ChoiceEntityId > 0) label += "   分支 " + action.ChoiceEntityId;
                    if (visible.TryGetValue(action.SourceEntityId, out var src)) help = Explain(src);
                }
                options.Items.Add(new ActionRow(action, label, help));
            }
            if (filter == 0) actions = options.Items.Cast<ActionRow>().ToArray();
            if (options.Items.Count > 0) options.SelectedIndex = 0;
            else if (state.Phase != "finished" && end.Enabled) details.Text = "没有其他操作，可以结束回合。";
        }
        finally { options.EndUpdate(); }
        UpdateButtons();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) hints.Dispose();
        base.Dispose(disposing);
    }
}
