using System.Net;
using SabberStoneCore.Model;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using static SoloStone.MatchLab.LabStyle;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;

namespace SoloStone.MatchLab;

internal sealed partial class SeatForm : Form
{
    private readonly IPEndPoint endpoint;
    private readonly GatewayLogin? gateway;
    private string EndpointLabel => gateway?.Host ?? endpoint.ToString();
    private readonly bool joining;
    private readonly bool offline;
    private readonly string playerId;
    private readonly string seatName;
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Windows.Forms.Timer heartbeat = new() { Interval = 30000 };
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage lobby = Page("房间");
    private readonly TabPage settings = Page("房规");
    private readonly TabPage play = Page("对局");
    private readonly TabPage recent = Page("记录");
    private readonly ListBox log = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly ComboBox mode = Combo(160);
    private readonly ComboBox deck = Combo(395);
    private readonly TextBox nickname = new() { Width = 162, MaxLength = 32, Anchor = AnchorStyles.Left };
    private readonly TextBox invite = new() { Width = 350, MaxLength = 64, PlaceholderText = "粘贴房间号", Anchor = AnchorStyles.Left };
    private readonly Label status = Label("正在连接…", true);
    private readonly Label platform = Label("");
    private readonly CheckBox practice = new() { AutoSize = true, Text = "平台陪练", Anchor = AnchorStyles.Left };
    private readonly CheckBox listed = new() { AutoSize = true, Text = "公开到大厅", Anchor = AnchorStyles.Left };
    private readonly TextBox roomTitle = new() { PlaceholderText = "公开房间名称", MaxLength = 48, Width = 245, Enabled = false };
    private readonly ComboBox rooms = Combo(332);
    private readonly Button refreshLobby = Button("刷新大厅");
    private readonly Button selectRoom = Button("选中");
    private readonly Button forgetRoom = Button("清除");
    private sealed record HallRow(LobbyEntryDto Entry)
    {
        public override string ToString() => Entry.Title + "   ·   " +
            ModeChoice.Modes.FirstOrDefault(m => m.Id == Entry.Mode)?.Name + (Entry.HeroDraft ? "   ·   职业禁选" : Entry.BanPick ? "   ·   套牌禁选" : "");
    }
    private readonly Label pool = Label("正在获取可用规则和套牌…");
    private readonly Label notice = Label("");
    private readonly Label policy = Label("");
    private readonly TextBox draftPreview = new() { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Dock = DockStyle.Fill };
    private readonly Label draftLabel = Label("等待双方进入房间", true);
    private readonly Label picks = Label("");
    private readonly Label bans = Label("");
    private readonly ComboBox choice = Combo(390);
    private readonly Button buildAfterPick = Button("按所选职业组牌");
    private readonly Label instruction = Label("双方依次禁用，再按 B、A 的顺序选择。");
    private readonly Button move = Button("提交", true);
    private readonly LocalDeckLibrary custom;
    private readonly RulesetCatalog editorCatalog = new();
    private readonly Button build = Button("自由组牌");
    private readonly Button edit = Button("编辑套牌");
    private readonly Button copyDeck = Button("复制套牌");
    private readonly Button pasteDeck = Button("粘贴代码");
    private readonly CheckBox linkGame = new() { Text = "游戏内操作 F6 / F9", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly System.Windows.Forms.Timer liveLink = new() { Interval = 150 };
    private SeatLink? link;
    private readonly Button enter;
    private string? listRequest;
    private string? priorSelection;
    private DeckListDto? currentList;
    private bool composing;
    private string? RoomId => invitation == null && joining && Guid.TryParse(invite.Text, out var room) ? room.ToString() : null;
    private bool Drafting => invitation != null ? invitation.Rules.NeedsDraft() : joining ? currentList?.Room?.Rules.NeedsDraft() == true : editor.DraftEnabled;
    private readonly Button copy = Button("复制房间号");
    private readonly Button leave = Button("返回大厅");
    private readonly Button retry = Button("重连");
    private readonly RoomEditor editor = new();
    private readonly GameTable board = new();
    private readonly ProofInspector proofs;
    private readonly TextBox preview = new() { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Dock = DockStyle.Fill };
    private readonly Dictionary<string, DeckItem> library = new(StringComparer.Ordinal);
    private MatchClient? client;
    private CancellationTokenSource? session;
    private MatchReadyDto? saved;
    private string? desiredMode;
    private string? pending;
    private string? loaded;
    private bool connected;
    private bool binding;
    private bool ended;
    private bool hasBoard;

    internal void LinkFromLauncher()
    {
        linkGame.Checked = true;
        wantsPresence = linkGame.Checked;
        if (wantsPresence) tabs.SelectedTab = friends;
    }

    internal event Action<string, string>? Invite;
    internal event Action<string>? ModeSelected;
    private static TabPage Page(string title) => new(title) { BackColor = Paper };
    private ModeChoice? Mode => mode.SelectedItem as ModeChoice;

    internal SeatForm(IPEndPoint endpoint, bool joining, bool pair, bool offline = false, FriendIdentity? device = null, GatewayLogin? gateway = null)
    {
        this.endpoint = endpoint;
        this.gateway = gateway;
        this.joining = joining;
        this.offline = offline;
        if (offline && (!IPAddress.IsLoopback(endpoint.Address) || joining || pair || gateway != null))
            throw new ArgumentException("离线练习只能使用本机对战区。");
        seatName = joining ? "B" : "A";
        playerId = LocalPlayerId(seatName);
        custom = new LocalDeckLibrary(seatName);
        Text = $"炉石传说离线畅玩版  ·  {seatName}   {(joining ? "加入房间" : "创建房间")}   /   {EndpointLabel}";
        Font = new Font("Microsoft YaHei UI", 10);
        ForeColor = Ink;
        BackColor = Paper;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(550, 530);
        KeyPreview = true;
        identity = device ?? new FriendIdentity(pair && joining);
        nickname.Text = offline ? "玩家 " + seatName : identity.Name ?? "玩家 " + seatName;
        invite.ReadOnly = !joining;
        invite.PlaceholderText = joining ? "粘贴房间号" : "创建后生成房间号";
        enter = Button(joining ? "加入房间" : "创建房间", true);
        proofs = new ProofInspector(seatName, Note);
        var seat = Label(seatName + (joining ? "  客席" : "  房主"), true);
        seat.ForeColor = Color.White;
        seat.BackColor = joining ? B : A;
        seat.Padding = new Padding(12, 6, 12, 6);
        if (offline)
        {
            Text = "SoloStone  ·  单机练习";
            seat.Text = "单机";
            enter.Text = "开始练习";
            practice.Text = "本机陪练";
            listed.Visible = roomTitle.Visible = invite.Visible = copy.Visible = linkGame.Visible = false;
        }
        var inspect = Button("牌序校验  F8");
        var header = Row(seat, status, inspect, linkGame, linkBoard, leave, retry);
        string guide = pair ? joining ? "A 创建后这里会自动填好房间号。选好套牌后加入。"
            : "选好模式和套牌，按需设置房规。创建后邀请会自动填入 B 窗口。"
            : joining ? "确认模式与房主一致，再粘贴对方的房间号。" : "将本机地址、模式和房间号告诉对方。";
        if (gateway != null && !pair)
            guide = joining ? "在大厅选择房间，或粘贴房主发来的房间号。双方须选择相同模式。"
                : "选好模式和套牌，在「好友约战」选择对手。也可以创建房间，只需发送房间号。";
        if (offline) guide = "选择一套牌或自由组牌，对手在本机运行。无需网络，不计入天梯。";
        if (!offline) ConfigureFriends();
        lobby.Controls.Add(Column(Label(guide), Row(Label("昵称"), nickname, Label("模式"), mode),
            Row(challengeStatus, acceptChallenge, declineChallenge),
            Row(Label("套牌"), deck, build, edit, pasteDeck, copyDeck), pool,
            joining ? Row(Label("大厅"), rooms, refreshLobby, selectRoom) : Row(listed, roomTitle, practice),
            offline ? Row(Label("本机独立对战 · 关闭窗口即退出")) :
                joining ? Row(Label("房间"), invite, copy, forgetRoom) : Row(Label("房间"), invite, copy), Row(enter, platform),
            policy, Label("套牌内容", true), preview));
        settings.Controls.Add(editor);
        buildAfterPick.Visible = false;
        var draft = Column(draftLabel, Row(choice, move, buildAfterPick), bans, picks, instruction, draftPreview);
        choice.SelectedIndexChanged += (_, _) =>
        {
            draftPreview.Text = choice.SelectedItem switch
            {
                DeckItem deck => DescribeDeck(deck),
                DraftChoice id when library.TryGetValue(id.Id, out var row) => DescribeDeck(row),
                DraftChoice id => "可供参考的本职业预设" + Environment.NewLine + string.Join(Environment.NewLine,
                    library.Values.Where(row => row.Deck.HeroId == id.Id).Select(row => "   " + row)),
                _ => ""
            };
        };
        buildAfterPick.Click += (_, _) => BuildForPickedHero();
        play.Controls.Add(board);
        play.Controls.Add(draft);
        board.Visible = false;
        recent.Controls.Add(log);
        tabs.TabPages.Add(lobby);
        if (!offline) tabs.TabPages.Add(friends);
        if (!joining && !offline) tabs.TabPages.Add(settings);
        tabs.TabPages.Add(play);
        tabs.TabPages.Add(recent);
        Controls.Add(Column(header, tabs, notice));
        notice.ForeColor = Color.FromArgb(145, 63, 28);
        notice.MaximumSize = new Size(820, 64);
        policy.MaximumSize = new Size(820, 100);
        status.MaximumSize = new Size(395, 50);
        linkBoard.Click += async (_, _) => await BeginBoard();
        linkGame.CheckedChanged += (_, _) =>
        {
            if (!linkGame.Checked)
            {
                liveLink.Stop();
                boardRequested = false;
                link?.Dispose();
                link = null;
                return;
            }
            try
            {
                if (!File.Exists(Path.GetFullPath(Path.Combine(SeatLink.Folder, "..", "..", "install.json"))))
                    throw new InvalidOperationException("请先准备 SoloStoneMods 测试副本。");
                link = new SeatLink(SeatLink.Folder);
                liveLink.Start();
                Note("已关联座位。好友约战上线后按 F6 邀请，F9 操作，F8 查看牌序。");
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            {
                linkGame.Checked = false;
                Note(e is InvalidOperationException ? e.Message : "无法接入游戏，请确认本机只关联了一个座位。");
            }
        };
        liveLink.Tick += async (_, _) =>
        {
            if (link == null || client == null) return;
            try
            {
                var current = link;
                await SendLobbyView(current);
                if (client == null || current != link) return;
                bool ready = connected && client.PeerOnline && pending == null && !ended;
                var action = link.Poll(board, client.State, ready && !boardRequested);
                var gesture = link.Board.PollBoard(client.State, ready);
                if (gesture != null) await Submit(ProtocolMessageTypes.BoardInput, gesture);
                else if (action != null) await Submit(ProtocolMessageTypes.Action, action);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                linkGame.Checked = false;
                Note("游戏内关联已断开，可在此窗口继续对战。");
            }
        };
        listed.CheckedChanged += (_, _) => RefreshButtons();
        practice.CheckedChanged += (_, _) => RefreshButtons();
        refreshLobby.Click += async (_, _) => await Send(Lobby, new { });
        selectRoom.Click += (_, _) =>
        {
            if (rooms.SelectedItem is HallRow row) AcceptInvite(row.Entry.MatchId, row.Entry.Mode);
        };
        forgetRoom.Click += (_, _) => { invite.Clear(); notice.Text = ""; };
        build.Click += (_, _) => Workshop(null);
        pasteDeck.Click += (_, _) => ExchangeDeck(paste: true);
        copyDeck.Click += (_, _) => ExchangeDeck(paste: false);
        edit.Click += (_, _) => Workshop((deck.SelectedItem as DeckItem)?.Deck);
        editor.DraftChanged += (_, _) => { if (!joining) RefreshButtons(); };
        enter.Click += async (_, _) => await EnterRoom();
        leave.Click += (_, _) => ReturnToLobby();
        retry.Click += (_, _) => { if (gateway?.Rejected != true || gateway.Prompt(this)) Start(); };
        move.Click += async (_, _) =>
        {
            if (client?.Draft is { Phase: "building" } && choice.SelectedItem is DeckItem selectedDeck)
            {
                var item = selectedDeck.Deck;
                await Submit(LockDeck, new LockDeckDto(item.HeroId, item.Cards, item.Sideboards));
            }
            else if (client?.Draft is { } d && choice.SelectedItem is DraftChoice selected)
                await Submit(DraftMove, new DraftMoveDto(selected.Id, d.Revision));
        };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(invite.Text); Note("已复制房间号"); }
            catch (Exception) { Note("剪贴板不可用，请手动复制。"); }
        };
        inspect.Click += (_, _) => proofs.Toggle(this);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.F8) { proofs.Toggle(this); e.Handled = true; } };
        mode.SelectedIndexChanged += async (_, _) => { if (!binding) await FetchDecks(); };
        deck.SelectedIndexChanged += (_, _) => { ShowDeck(); RefreshButtons(); };
        nickname.TextChanged += (_, _) => RefreshButtons();
        invite.TextChanged += async (_, _) =>
        {
            RefreshButtons();
            if (joining && saved == null && RoomId != currentList?.Room?.MatchId) await FetchDecks();
        };
        board.Play += async action => await Submit(ProtocolMessageTypes.Action, action);
        heartbeat.Tick += async (_, _) =>
        {
            if (!connected || pending != null) return;
            if (self != null && saved == null) await RequestPeople();
            else await Send(Ping, new { });
        };
        Shown += (_, _) => { heartbeat.Start(); Start(); };
        FormClosed += (_, _) =>
        {
            lifetime.Cancel();
            session?.Cancel();
            identity.Dispose();
            heartbeat.Dispose();
            liveLink.Dispose();
            link?.Dispose();
            proofs.Dispose();
            lifetime.Dispose();
        };
        RefreshButtons();
    }

    private static string LocalPlayerId(string seat)
    {
        try
        {
            Directory.CreateDirectory(DisplaySettings.Root);
            var file = Path.Combine(DisplaySettings.Root, $"seat-{seat}.txt");
            if (File.Exists(file) && Guid.TryParse(File.ReadAllText(file), out var existing)) return existing.ToString("N");
            string id = Guid.NewGuid().ToString("N");
            File.WriteAllText(file, id);
            return id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Guid.NewGuid().ToString("N"); }
    }

    private void ShowDeck() => preview.Text = deck.SelectedItem is DeckItem selected ? DescribeDeck(selected) : "";

    private static string DescribeDeck(DeckItem selected)
    {
        static string DescribeCard(string id) => Cards.TryFromId(id, out var card) && card.Name != null
            ? $"{card.Cost,2} 费   {card.Name}    ·   {id}" : id;
        var lines = selected.Deck.Cards.GroupBy(id => id).Select(g => $"   {g.Count()} ×   {DescribeCard(g.Key)}").ToList();
        if (selected.Deck.Sideboards != null)
            foreach (var row in selected.Deck.Sideboards)
                lines.AddRange(row.Value.Select(id => "    " + row.Key + "   →   " + DescribeCard(id)));
        return string.Join(Environment.NewLine, lines);
    }

    private void Note(string message)
    {
        if (IsDisposed) return;
        notice.Text = message;
        Log(message);
    }

    private void Log(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        if (log.Items.Count >= 400) log.Items.RemoveAt(0);
        log.Items.Add($"{DateTime.Now:HH:mm:ss}    {message}");
        log.TopIndex = log.Items.Count - 1;
    }

    internal void AcceptInvite(string room, string id)
    {
        if (invitation != null) return;
        if (saved != null && !ended) { Note("另一方已创建新房间。请先返回大厅。"); return; }
        if (ended) ReturnToLobby();
        UseMode(id);
        invite.Text = room;
        Note("邀请已填入。选好套牌后点击加入房间。");
    }

    internal void UseMode(string id)
    {
        if (saved != null || invitation != null) return;
        desiredMode = id;
        var item = mode.Items.Cast<ModeChoice>().FirstOrDefault(m => m.Id == id);
        if (item != null) mode.SelectedItem = item;
    }

    private void RefreshButtons()
    {
        bool idle = connected && pending == null;
        bool inLobby = idle && saved == null && invitation == null && loginRequest == null && nonceRequest == null;
        bool choosing = inLobby || idle && saved == null && Receiving;
        bool casual = Mode?.Id is "standard_casual" or "classic_casual";
        if (offline) practice.Checked = true;
        else if (!casual || Drafting || joining) practice.Checked = false;
        practice.Enabled = !offline && inLobby && casual && !Drafting && !joining;
        if (practice.Checked) listed.Checked = false;
        nickname.Enabled = inLobby && self == null;
        editor.Enabled = inLobby;
        listed.Enabled = !offline && inLobby && !practice.Checked;
        roomTitle.Enabled = listed.Checked && inLobby;
        rooms.Enabled = refreshLobby.Enabled = forgetRoom.Enabled = inLobby;
        selectRoom.Enabled = inLobby && rooms.SelectedItem != null;
        mode.Enabled = inLobby && RoomId == null;
        deck.Enabled = choosing && !Drafting;
        build.Enabled = choosing && !Drafting && CanEdit();
        edit.Enabled = build.Enabled && deck.SelectedItem != null;
        pasteDeck.Enabled = build.Enabled;
        copyDeck.Enabled = edit.Enabled;
        invite.ReadOnly = !joining || !inLobby;
        copy.Enabled = Guid.TryParse(invite.Text, out _);
        enter.Enabled = inLobby && Mode != null && Mode.Id == loaded && (deck.SelectedItem != null || Drafting)
            && !string.IsNullOrWhiteSpace(nickname.Text) && (!joining || copy.Enabled && RoomId == currentList?.Room?.MatchId);
        if (offline) challengeStatus.Visible = acceptChallenge.Visible = declineChallenge.Visible = false;
        UpdateFriends();
        leave.Visible = saved != null;
        retry.Visible = !connected;
        bool online = idle && client?.PeerOnline == true;
        bool picking = client?.Draft is { Phase: "building" } buildState && !Locked(buildState);
        move.Enabled = online && choice.SelectedItem != null && (picking || client?.Draft?.ActiveSeat == saved?.Seat);
        buildAfterPick.Enabled = online && picking && CanEdit();
        board.SetBusy(!online);
        linkBoard.Visible = client?.Room?.BoardAvailable == true && !ended;
        linkBoard.Enabled = online && !boardRequested && attachedPeer != client && client?.State is { Phase: "mulligan" } current
            && current.LegalActions.Any(o => o.Kind == ClientActionKind.Mulligan);
    }

    private async Task FetchDecks()
    {
        if (!connected || Mode is not ModeChoice selected || saved != null) return;
        loaded = null;
        priorSelection = (deck.SelectedItem as DeckItem)?.Deck.Id ?? priorSelection;
        currentList = null;
        desiredMode = selected.Id;
        deck.Items.Clear();
        library.Clear();
        pool.Text = "正在读取套牌…";
        RefreshButtons();
        if (invitation == null) ModeSelected?.Invoke(selected.Id);
        listRequest = client!.NextId();
        await Send(Decks, new DeckListRequestDto(selected.Id, RoomId), listRequest);
    }

    private async Task EnterRoom()
    {
        if (!enter.Enabled || Mode is not ModeChoice current) return;
        var item = Drafting ? new PresetDto("", "", "", []) : ((DeckItem)deck.SelectedItem!).Deck;
        if (joining)
            await Submit(JoinMatch, new JoinMatchRequestDto(Guid.Parse(invite.Text).ToString(), playerId,
                nickname.Text.Trim(), item.HeroId, item.Cards, item.Sideboards, current.Id));
        else
            await Submit(CreateMatch, new CreateMatchRequestDto(current.Id, playerId, nickname.Text.Trim(),
                item.HeroId, item.Cards, current.Ruleset, editor.Read(), item.Sideboards,
                listed.Checked ? string.IsNullOrWhiteSpace(roomTitle.Text) ? nickname.Text.Trim() + " 的房间" : roomTitle.Text.Trim() : null, practice.Checked));
    }

    private void ReturnToLobby()
    {
        if (!ended && connected && client?.State?.PlayerView != null &&
            MessageBox.Show(this, "离开后断线超时会判负。确认离开？", "返回大厅", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        linkGame.Checked = false;
        boardRequested = false;
        attachedPeer = null;
        connected = false;
        saved = null;
        ResetFriends();
        ended = hasBoard = false;
        invite.Clear();
        notice.Text = policy.Text = "";
        tabs.SelectedTab = lobby;
        proofs.ResetForLobby();
        board.Visible = false;
        draftLabel.Text = "等待双方进入房间";
        picks.Text = bans.Text = "";
        choice.Items.Clear();
        draftPreview.Clear();
        Start();
    }

    private void ShowState(StateSnapshotDto snapshot)
    {
        if (snapshot.Phase == "waiting_for_players") { status.Text = "房间已创建，等待对方加入"; return; }
        if (!hasBoard || snapshot.Phase == "finished") tabs.SelectedTab = play;
        hasBoard = true;
        play.Controls.OfType<TableLayoutPanel>().Single().Visible = false;
        board.Visible = true;
        board.Display(snapshot);
        proofs.Display(this, snapshot);
        ended = snapshot.Phase == "finished";
        status.Text = ended ? "对局结束" : "对局中   ·   " + ModeChoice.Modes.First(m => m.Id == saved!.Mode).Name;
    }
}
