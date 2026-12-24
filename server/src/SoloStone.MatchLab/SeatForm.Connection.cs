using System.Net.Sockets;
using System.Text.Json;
using SoloStone.Server.Protocol;
using static SoloStone.MatchLab.LabStyle;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;

namespace SoloStone.MatchLab;

internal sealed partial class SeatForm : Form
{
    private async Task Send<T>(string kind, T body, string? id = null)
    {
        var current = client;
        if (current == null || session == null || !connected) return;
        try { await current.SendAsync(kind, body, session.Token, id); }
        catch (Exception error) when (NetworkFailure(error))
        {
            if (client == current) await current.DisposeAsync();
        }
    }

    private async Task Submit<T>(string kind, T body)
    {
        if (pending != null || !connected || client == null) return;
        pending = client.NextId();
        notice.Text = "";
        RefreshButtons();
        await Send(kind, body, pending);
    }

    private void Start()
    {
        session?.Cancel();
        session = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        _ = Run(session);
    }

    private static bool NetworkFailure(Exception e) => e is IOException or SocketException or OperationCanceledException
        or ObjectDisposedException or InvalidDataException or JsonException;

    private async Task Run(CancellationTokenSource owner)
    {
        var ct = owner.Token;
        try
        {
            var rulesets = ModeChoice.Modes.Select(m => m.Ruleset).Distinct().ToArray();
            for (int retryCount = 0; !ct.IsCancellationRequested; retryCount++)
            {
                connected = false;
                pending = null;
                ResetFriends();
                RefreshButtons();
                status.Text = retryCount == 0 ? "正在连接…" : $"正在重连 · 第 {retryCount} 次";
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(8));
                    await using var connection = gateway != null
                        ? await gateway.ConnectAsync(rulesets, timeout.Token)
                        : await MatchClient.ConnectAsync(endpoint, rulesets, timeout.Token, PlayerIdentity.AssignmentClient);
                    ct.ThrowIfCancellationRequested();
                    client = connection;
                    connected = true;
                    if (saved != null)
                    {
                        pending = connection.NextId();
                        await connection.SendAsync(ResumeMatch, new ResumeMatchRequestDto(saved.ResumeToken, proofs.LastRevision), ct, pending,
                            matchId: saved.MatchId);
                    }
                    else
                    {
                        binding = true;
                        mode.Items.Clear();
                        var all = ModeChoice.Modes.Where(m => connection.Hello.RulesetIds.Contains(m.Ruleset)
                            && (!offline || m.Id is "standard_casual" or "classic_casual")).ToArray();
                        mode.Items.AddRange(all);
                        mode.SelectedItem = all.FirstOrDefault(m => m.Id == desiredMode) ?? all[0];
                        binding = false;
                        status.Text = offline ? "本机陪练已就绪" : "已连接   " + EndpointLabel;
                        platform.Text = connection.Hello.PlatformRules.BanPick ? "平台启用禁选" : "可用预设由主机提供";
                        policy.Text = Policy(connection.Hello.PlatformRules);
                        await FetchDecks();
                        if (joining) await Send(Lobby, new { });
                        if (wantsPresence) await RegisterPlayer();
                    }
                    ct.ThrowIfCancellationRequested();
                    RefreshButtons();
                    while (true)
                    {
                        var message = await connection.ReadAsync(ct);
                        ct.ThrowIfCancellationRequested();
                        if (message.Type is IdentityNonce or PlayerRoster or LeaveRoster or ChallengeNotice or ChallengeEnded)
                            await HandleSocial(connection, message);
                        else HandleMessage(connection, message);
                        if (message.Type == StateSnapshot || message.Type == DraftState) retryCount = 0;
                        if (message.Type == Error && saved != null && connection.Ready == null)
                            throw new IOException("resume_refused");
                    }
                }
                catch (Exception ex) when (NetworkFailure(ex))
                {
                    if (ct.IsCancellationRequested) return;
                    connected = false;
                    if (boardRequested) EndBoard();
                    client = null;
                    RefreshButtons();
                    if (ended || retryCount >= 5 || ex is InvalidDataException or JsonException)
                    {
                        status.Text = ended ? "对局结束" : "已断开";
                        if (!ended) Note("无法连接或恢复对局，可重连或返回大厅。 " + ex.Message);
                        return;
                    }
                    await Task.Delay(Math.Min(3000, (retryCount + 1) * 700), ct);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!ct.IsCancellationRequested)
            {
                connected = false;
                status.Text = "客户端已暂停";
                Note(e.GetType().Name + "  " + e.Message);
                RefreshButtons();
            }
        }
        finally
        {
            if (ReferenceEquals(session, owner)) session = null;
            owner.Dispose();
        }
    }

    private static string Policy(RoomRulesDto rules) => string.Join("   ", new[]
    {
        rules.HeroBanPick ? "启用职业禁选" : rules.BanPick ? "启用套牌禁选" : "",
        rules.BannedHeroes?.Count > 0 ? "禁用职业 " + string.Join("、", rules.BannedHeroes.Select(Hero)) : "",
        rules.BannedCards?.Count > 0 ? "禁用卡牌 " + string.Join("、", rules.BannedCards) : "",
        rules.BannedDecks?.Count > 0 ? "禁用套牌 " + string.Join("、", rules.BannedDecks) : ""
    }.Where(s => s.Length != 0));

    private void HandleMessage(MatchClient connection, ProtocolEnvelope message)
    {
        if (pending != null && pending == message.RequestId && message.Type is StateSnapshot or DraftState or Error)
            pending = null;
        switch (message.Type)
        {
            case Lobby:
                var hall = message.Read<LobbyDto>();
                rooms.Items.Clear();
                foreach (var entry in hall.Rooms) rooms.Items.Add(new HallRow(entry));
                if (rooms.Items.Count != 0) rooms.SelectedIndex = 0;
                if (RoomId == null && rooms.Items.Count == 0) Note("当前没有公开房间，可直接输入邀请房间号。");
                break;
            case Decks:
                var result = message.Read<DeckListDto>();
                if (message.RequestId != listRequest || RoomId != result.Room?.MatchId || saved != null) return;
                binding = true;
                mode.SelectedItem = mode.Items.Cast<ModeChoice>().Single(m => m.Id == result.Mode);
                binding = false;
                desiredMode = result.Mode;
                currentList = result;
                loaded = result.Mode;
                var limits = result.PlatformRules ?? connection.Hello.PlatformRules;
                editor.SetChoices(result.Decks, limits);
                policy.Text = Policy(result.Room?.Rules ?? limits);
                platform.Text = Drafting ? "本房启用禁选，双方进房后再选择" : "普通房可自由组牌";
                LoadLibrary(priorSelection);
                break;
            case MatchReady:
                bool created = saved == null && invitation == null;
                invitation = null;
                saved = connection.Ready!;
                invite.Text = saved.MatchId;
                if (!joining && created && !practice.Checked) Invite?.Invoke(saved.MatchId, saved.Mode);
                if (!created) Note("已恢复连接，以下为主机确认的最新状态。");
                break;
            case RoomInfo:
                var room = connection.Room!;
                if (room.Practice) Log("平台陪练   ·   不计入天梯");
                policy.Text = Policy(room.Rules);
                Log("房规  " + room.RulesetId + "   " + policy.Text);
                Log("引擎  " + room.EngineBuild);
                break;
            case PeerStatus:
                var peer = message.Read<PeerStatusDto>();
                Note(peer.Connected ? "对方已回来" : $"对方已断线，将保留座位 {peer.ReconnectSeconds} 秒。");
                break;
            case DraftState:
                ShowDraft(connection.Draft!);
                break;
            case EventBatch:
                foreach (var row in message.Read<EventBatchDto>().Events)
                    Log($"#{row.Sequence}   {Seat(row.Seat)}   {row.Kind}    {row.CardId}  " +
                        (row.TargetEntityId == 0 ? "" : "→ #" + row.TargetEntityId) + (row.Amount == 0 ? "" : "  " + row.Amount));
                break;
            case StateSnapshot:
                ShowState(connection.State!);
                break;
            case BoardFrame:
                if (link != null && boardRequested) DeliverBoard(connection, message.Read<SignedBoardDto>().Frame);
                break;
            case Error:
                var error = message.Read<ErrorDto>();
                if (message.RequestId != null && (message.RequestId == nonceRequest || message.RequestId == loginRequest))
                {
                    wantsPresence = false;
                    nonceRequest = loginRequest = null;
                }
                if (boardRequested && error.Code.StartsWith("board_", StringComparison.Ordinal)) EndBoard();
                if (error.Snapshot != null) ShowState(error.Snapshot);
                Note(ErrorText(error.Code) + "  (" + error.Code + ")");
                break;
        }
        RefreshButtons();
    }

    private static string ErrorText(string code) => code switch
    {
        "already_ready" => "已确认，正在等待另一位玩家。",
        "identity_online" => "该固定玩家编号已在其他窗口上线。双窗口测试请用同机双窗口入口。",
        "invalid_identity" or "identity_expired" => "身份确认失败，请重新上线。",
        "identity_required" => "请先在好友约战页上线。",
        "player_offline" => "好友已下线，请刷新在线名单。",
        "challenge_self" => "不能向自己的玩家编号发起挑战。",
        "player_busy" or "challenge_pending" => "玩家正有约战或正在对局。",
        "challenge_cooldown" => "请等待三秒再邀请。",
        "challenge_not_found" or "challenge_not_recipient" => "没有可供此账号接受的约战。",
        "board_requires_opening" => "棋盘只能在本座位确认换牌前接入",
        "board_not_attached" or "board_unavailable" => "此对战区没有启用原生棋盘，可在桌面窗口继续",
        "board_out_of_sync" => "棋盘已暂停，请在当前窗口继续操作",
        "illegal_board_input" => "棋盘操作无效，请改用桌面窗口",
        "practice_requires_casual" => "陪练仅适用于未公开且未开启禁选的普通房间",
        "no_practice_deck" => "当前规则没有可供陪练使用的套牌",
        "admissions_paused" => "平台已暂停创建新房间",
        "banned_card" => "套牌中含有禁用卡，请更换套牌",
        "banned_hero" => "当前职业被禁用，请更换套牌",
        "banned_deck" => "这套牌已禁用，请更换套牌",
        "unknown_banned_card" => "请检查禁用卡牌 ID",
        "not_enough_heroes" => "启用职业禁选至少需要四个可用职业",
        "conflicting_draft" => "职业禁选和套牌禁选只能选一种",
        "deck_locked" => "套牌已经锁定",
        "unpicked_hero" => "请提交所选职业的套牌",
        "not_enough_decks" => "启用禁选需要至少四套合法套牌",
        "match_not_found" => "未找到房间，请核对房间号",
        "match_full" => "房间已满",
        "room_mode_mismatch" => "房间模式不同，请重新输入房间号",
        "invalid_deck_code" => "套牌代码不完整，请重新复制整套牌或完整代码。",
        "deck_code_format" => "套牌与当前模式不符，请切换模式再选牌。",
        "invalid_hero" => "无法识别套牌职业，请检查英雄和版本。",
        "hero_not_in_format" => "此模式不支持该职业，请切换对战模式。",
        "wrong_class" => "套牌含有其他职业的卡牌，请检查职业限制。",
        "unknown_deck_code_card" or "unsupported_card" => "当前版本不支持其中的卡牌，请更换或编辑套牌。",
        "deck_must_have_30_cards" => "这套牌需要正好 30 张卡，请先在收藏中补齐或调整。",
        "deck_must_have_40_cards" => "这套牌需要正好 40 张卡，请先在收藏中补齐或调整。",
        "invalid_sideboard" => "备选栏需要调整",
        "invalid_deck" or "invalid_bundle" or "copy_limit" or "rune_limit" => "套牌不符合当前组牌规则",
        "ruleset_mismatch" or "card_not_in_format" => "请与房主选择相同的模式和版本",
        "stale_version" or "illegal_action" => "局面已变化，请重新选择",
        "room_expired" or "room_cancelled" => "房间已关闭，请返回大厅",
        "resume_refused" => "暂时无法恢复该座位",
        _ => "主机拒绝了本次请求"
    };

    private sealed record DraftChoice(string Id, string Name)
    {
        public override string ToString() => Name;
    }

}
