using System.Security.Cryptography;
using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;

namespace SoloStone.MatchLab;

internal sealed partial class SeatForm
{
    private readonly TabPage friends = Page("好友约战");
    private readonly Label playerNumber = Label("未上线");
    private readonly Label challengeStatus = Label("");
    private readonly Label friendInfo = Label("");
    private readonly Button goOnline = Button("上线接收约战", true);
    private readonly Button copyNumber = Button("复制我的编号");
    private readonly Button updateRoster = Button("刷新");
    private readonly Button favorite = Button("收藏好友");
    private readonly Button challengeButton = Button("发起约战", true);
    private readonly Button acceptChallenge = Button("接受并开局", true);
    private readonly Button declineChallenge = Button("拒绝");
    private readonly ListBox people = new() { Dock = DockStyle.Fill, IntegralHeight = false, ItemHeight = 30 };
    private readonly TextBox findPlayer = new() { Width = 320, PlaceholderText = "输入玩家编号或昵称", MaxLength = 48 };
    private readonly FriendIdentity identity;
    private PlayerCardDto? self;
    private string? nonceRequest, loginRequest;
    private bool wantsPresence;
    private IReadOnlyList<PlayerCardDto> players = [];
    private ChallengeNoticeDto? invitation;
    private bool Receiving => self != null && invitation != null &&
        (invitation.Assigned ? !invitation.SelfReady : invitation.To.Id == self.Id);
    private PlayerCardDto? Rival => invitation == null ? null : invitation.From.Id == self?.Id ? invitation.To : invitation.From;
    private string InvitationLabel => invitation?.Assigned == true ?
        (invitation.SelfReady ? "已准备 · 等待对方" : invitation.OtherReady ? "平台约战 · 对方已准备" : "平台约战 · 请确认")
        : Receiving ? "收到约战" : "等待接受";
    private sealed record Person(PlayerCardDto Card, bool Favorite, bool Online)
    {
        public override string ToString() => (Favorite ? "★   " : "") + Card.Name + "   ·   " +
            (!Online ? "离线" : Card.Busy ? "忙碌" : "在线") + "   ·   " + Card.Id;
    }

    private void ConfigureFriends()
    {
        friendInfo.MaximumSize = new Size(760, 80);
        challengeStatus.MaximumSize = new Size(770, 90);
        friends.Controls.Add(Column(Row(Label("我的编号", true), playerNumber, copyNumber),
            Row(goOnline, updateRoster, findPlayer), Label("上线后同一区的玩家可见你的昵称和固定编号。收藏仅保存在本机。"),
            people, friendInfo, Row(favorite, challengeButton, ButtonToLobby())));
        goOnline.Click += async (_, _) =>
        {
            if (self == null) await RegisterPlayer();
            else
            {
                wantsPresence = false;
                await Send(LeaveRoster, new { });
            }
        };
        updateRoster.Click += async (_, _) => await RequestPeople();
        findPlayer.TextChanged += (_, _) => PopulateFriends();
        people.SelectedIndexChanged += (_, _) => UpdateFriends();
        favorite.Click += (_, _) =>
        {
            if (people.SelectedItem is not Person person || self == null) return;
            if (!identity.Favorites.Remove(person.Card.Id))
            {
                if (identity.Favorites.Count >= 128) { friendInfo.Text = "已收藏 128 位玩家。"; return; }
                identity.Favorites[person.Card.Id] = person.Card.Name;
            }
            StoreContacts();
            PopulateFriends();
        };
        copyNumber.Click += (_, _) =>
        {
            try { if (self != null) Clipboard.SetText(self.Id); }
            catch (System.Runtime.InteropServices.ExternalException) { Note("剪贴板暂不可用。"); }
        };
        challengeButton.Click += async (_, _) =>
        {
            if (people.SelectedItem is Person target) await InviteSelected(target.Card.Id);
        };
        acceptChallenge.Click += async (_, _) => await AnswerInvitation(true);
        declineChallenge.Click += async (_, _) => await AnswerInvitation(false);
        tabs.SelectedIndexChanged += async (_, _) =>
        {
            if (tabs.SelectedTab == friends && self != null) await RequestPeople();
        };
        Button ButtonToLobby()
        {
            var b = Button("返回选牌");
            b.Click += (_, _) => tabs.SelectedTab = lobby;
            return b;
        }
    }

    private void StoreContacts()
    {
        try { if (self != null) identity.Save(self.Name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        { Note("本机无法保存好友设置，本次会话仍可继续。"); }
    }

    private bool HasSocial => !offline && client?.Hello.ServerBuild == "hou-v3-invites1";
    private async Task RegisterPlayer()
    {
        if (!HasSocial || saved != null || !connected || nonceRequest != null || loginRequest != null ||
            string.IsNullOrWhiteSpace(nickname.Text)) return;
        wantsPresence = true;
        nonceRequest = client!.NextId();
        RefreshButtons();
        await Send(IdentityNonce, new { }, nonceRequest);
    }

    private Task RequestPeople() => self != null && saved == null && connected && pending == null
        ? Send(PlayerRoster, new RosterQueryDto()) : Task.CompletedTask;

    private void PopulateFriends()
    {
        string? before = (people.SelectedItem as Person)?.Card.Id;
        string q = findPlayer.Text.Trim();
        var known = players.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var rows = players.Select(p => new Person(p, identity.Favorites.ContainsKey(p.Id), true))
            .Concat(identity.Favorites.Where(p => !known.Contains(p.Key) && p.Key != self?.Id)
                .Select(p => new Person(new(p.Key, p.Value), true, false)))
            .Where(p => p.Card.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Card.Id.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Online).ThenByDescending(p => p.Favorite).ThenBy(p => p.Card.Name).ToArray();
        people.BeginUpdate();
        people.Items.Clear();
        people.Items.AddRange(rows);
        people.SelectedItem = rows.FirstOrDefault(p => p.Card.Id == before);
        if (people.SelectedIndex < 0 && rows.Length > 0) people.SelectedIndex = 0;
        people.EndUpdate();
        UpdateFriends();
    }

    private void UpdateFriends()
    {
        if (offline) return;
        bool idle = connected && saved == null && pending == null && HasSocial;
        bool free = idle && invitation == null && nonceRequest == null && loginRequest == null;
        var target = people.SelectedItem as Person;
        var selected = (deck.SelectedItem as DeckItem)?.Deck;
        playerNumber.Text = self?.Id ?? (HasSocial ? "未上线" : "此版本未启用好友约战");
        copyNumber.Enabled = self != null;
        goOnline.Enabled = free && !string.IsNullOrWhiteSpace(nickname.Text);
        goOnline.Text = self == null ? "上线接收约战" : "下线并编辑昵称";
        updateRoster.Enabled = idle && self != null;
        favorite.Enabled = self != null && target != null;
        favorite.Text = target?.Favorite == true ? "取消收藏" : "收藏好友";
        bool ready = Mode != null && Mode.Id == loaded && (selected != null || Drafting);
        challengeButton.Enabled = free && self != null && target is { Online: true, Card.Busy: false } &&
            ready && RoomId == null && !practice.Checked;
        friendInfo.Text = self == null ? "先在房间页填写昵称，再上线。可以复制编号让朋友准确找到你。" :
            $"当前选择   {Mode?.Name}   /   {(Drafting ? "入场后禁选" : selected?.Name ?? "请先选牌")}。到房间页可更换套牌。";
        challengeStatus.Visible = acceptChallenge.Visible = declineChallenge.Visible = invitation != null && saved == null;
        enter.Visible = invitation == null;
        if (invitation != null)
        {
            var other = Rival!;
            challengeStatus.Text = InvitationLabel + "  " + other.Name + "  ·  " + other.Id +
                "  ·  " + Mode?.Name + "  ·  " + invitation.Expires.LocalDateTime.ToString("HH:mm:ss") + " 前有效";
            acceptChallenge.Visible = Receiving && saved == null;
            acceptChallenge.Text = invitation.Assigned ? "确认准备" : "接受并开局";
            acceptChallenge.Enabled = Receiving && idle && ready && !composing;
            declineChallenge.Text = Receiving ? "拒绝" : "撤回约战";
            declineChallenge.Enabled = idle;
        }
    }

    private async Task InviteSelected(string targetId)
    {
        if (self == null || invitation != null || Mode == null || saved != null || RoomId != null ||
            practice.Checked || !players.Any(p => p.Id == targetId && !p.Busy) || Mode.Id != loaded) return;
        var selected = Drafting ? new PresetDto("", "", "", []) : (deck.SelectedItem as DeckItem)?.Deck;
        if (selected == null) return;
        await Submit(SendChallenge, new ChallengeDto(targetId, Mode.Id, Mode.Ruleset, selected.HeroId,
            selected.Cards, selected.Sideboards, joining ? null : editor.Read()));
    }

    private async Task AnswerInvitation(bool accept)
    {
        if (invitation == null || saved != null || accept && (!Receiving || !acceptChallenge.Enabled)) return;
        var selected = (deck.SelectedItem as DeckItem)?.Deck;
        await Submit(AnswerChallenge, !accept || invitation.Rules.NeedsDraft()
            ? new ChallengeAnswerDto(invitation.Id, accept)
            : new ChallengeAnswerDto(invitation.Id, true, selected!.HeroId, selected.Cards, selected.Sideboards));
    }

    private void ResetFriends()
    {
        self = null;
        nonceRequest = loginRequest = null;
        invitation = null;
        players = [];
        PopulateFriends();
    }

    private async Task HandleSocial(MatchClient connection, ProtocolEnvelope msg)
    {
        if (connection != client || saved != null) return;
        switch (msg.Type)
        {
            case IdentityNonce when msg.RequestId == nonceRequest && nonceRequest != null:
                nonceRequest = null;
                try
                {
                    var proof = identity.Sign(msg.Read<IdentityNonceDto>(), nickname.Text);
                    loginRequest = connection.NextId();
                    await Send(IdentifyPlayer, proof, loginRequest);
                }
                catch (Exception e) when (e is CryptographicException or IOException or InvalidDataException or PlatformNotSupportedException)
                { wantsPresence = false; loginRequest = null; Note("此电脑无法建立玩家身份，仍可使用房间号。"); }
                break;
            case PlayerRoster:
                var roster = msg.Read<RosterDto>();
                if (roster.Self.Id != identity.Number || roster.Players == null || roster.Players.Count > 512 ||
                    roster.Players.Any(p => p == null || !PlayerIdentity.IsId(p.Id) || p.Name == null || p.Name.Length > 32 ||
                        p.Name.Any(char.IsControl))) throw new InvalidDataException("invalid_player_roster");
                if (loginRequest != null && msg.RequestId == loginRequest)
                {
                    loginRequest = null;
                    if (roster.Self.Name != nickname.Text.Trim()) throw new InvalidDataException("unexpected_player_name");
                    self = roster.Self;
                    StoreContacts();
                }
                if (self == null) return;
                players = roster.Players;
                PopulateFriends();
                break;
            case LeaveRoster:
                ResetFriends();
                break;
            case ChallengeNotice:
                var notice = msg.Read<ChallengeNoticeDto>();
                var choice = mode.Items.Cast<ModeChoice>().FirstOrDefault(m => m.Id == notice.Mode && m.Ruleset == notice.RulesetId);
                if (self == null || choice == null || notice.From == null || notice.To == null ||
                    (self.Id != notice.To.Id && self.Id != notice.From.Id) || !Guid.TryParseExact(notice.Id, "N", out _) ||
                    notice.Rules == null) throw new InvalidDataException("invalid_invitation");
                bool newInvite = invitation?.Id != notice.Id;
                invitation = notice;
                this.notice.Text = "";
                if (pending == msg.RequestId) pending = null;
                tabs.SelectedTab = lobby;
                if (newInvite && Receiving)
                {
                    binding = true;
                    mode.SelectedItem = choice;
                    binding = false;
                    practice.Checked = false;
                    policy.Text = Policy(notice.Rules);
                    await FetchDecks();
                }
                break;
            case ChallengeEnded:
                var end = msg.Read<ChallengeEndDto>();
                if (invitation?.Id != end.Id) return;
                invitation = null;
                pending = null;
                Note(end.Reason switch { "expired" => "约战已过期。", "declined" => "约战已拒绝。",
                    "cancelled" => "约战已撤回。", "operator_cancelled" => "运营方已取消约战。", "policy_changed" => "房规已变更，请重新邀请。", _ => "对方已下线。" });
                await FetchDecks();
                await RequestPeople();
                break;
        }
        RefreshButtons();
    }
}
