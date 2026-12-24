# 玩家接入与跨端联调

中央平台负责规则、发牌与结算。PC、移动端或命令行玩家只持有自己的视图和允许提交的操作。管理台的接口、管理密钥和运营回放都不属于玩家协议。本机与可信局域网使用 TCP。受邀测试可通过 [WSS 网关](INVITED-MATCHES.md)接入，使用同一套玩家消息。暂未提供 Android 或 iOS 安装包。

## 可选的固定身份与定向邀请

原有房间号流程继续使用 v3。仅当 `hello_ack.server_build` 为 `hou-v3-invites1` 且用户主动上线时，客户端才使用下面的扩展。数据结构见 [Challenges.cs](../server/src/SoloStone.Server.Protocol/Challenges.cs)，跨端实现复用它的字段顺序、UTF-8 消息和签名格式。

1. 登录时请求 `identity_nonce`。平台返回当前连接专用的随机挑战值，60 秒内有效，只可使用一次。调用平台的 P-256 签名库签署挑战值与昵称。使用 `identify_player` 发送名称、公钥和签名，平台返回自己的固定编号与同区在线名单。私钥始终保留在本机密钥库。
2. `player_roster` 可以按完整编号过滤。昵称不唯一。当前编号由规范公钥派生，换名字不会改变编号。设备身份用于可信局域网，尚无账号找回、跨设备迁移和正式身份认证服务。同一编号同时只允许一个连接上线。
3. `send_challenge` 指定对方编号、模式、规则版本、牌表和可选附加限制。服务端只向双方返回 `challenge_notice`，其中没有发起方的牌表、手牌或恢复凭据。等待中的邀请不占公开房间。接收者用 `decks` 读取对应模式下的可用牌表。
4. 通过 `answer_challenge` 携带原邀请标识、接受意愿和自己的组牌选择。只有目标玩家可以接受。启用禁选时进入选择流程后再定牌。拒绝、撤回、过期、网络断开或政策更改会触发 `challenge_ended`。每个玩家同时只处理一条邀请，三秒内不得重复发起。
5. 正常接受后复用 `match_ready`、`room_info`、换牌和对局流程。席位以服务端结果为准。F6 桥只处理本地玩家明确选择的一个编号索引和一份主动提交的套牌，使用一次性界面标识。移动端可以直接调用玩家协议，不依赖桌面文件桥。
6. `leave_roster` 清除在线身份和未接受邀请。私有密钥、管理密钥和玩家存档都不属于网络载荷。签名只用于确认本连接持有对应设备身份，普通 TCP 传输为明文，不要将该端口直接暴露到公网。

## 最小依赖

- C# 客户端引用 [SoloStone.Server.Protocol](../server/src/SoloStone.Server.Protocol/SoloStone.Server.Protocol.csproj)。目标框架为 .NET 10。项目名中的 Server 沿用现有目录命名。它不引用 Host、Rules、Core、SabberStone、Windows Forms、Unity 或游戏库。
- [SoloStone.Player](../server/samples/SoloStone.Player) 是可编译的独立示例。普通房的自动操作使用共享的 [PracticePilot](../shared/MatchPractice/PracticePilot.cs)，只阅读当前座位的合法动作。示例无需本机卡牌数据、管理端或游戏本体。
- 原生应用还可按下文实现 JSON Lines 客户端。以 [消息定义](../server/src/SoloStone.Server.Protocol/ProtocolMessageTypes.cs)、[请求结构](../server/src/SoloStone.Server.Protocol/ProtocolDtos.cs)、[房间结构](../server/src/SoloStone.Server.Protocol/RoomDtos.cs)和[快照结构](../server/src/SoloStone.Server.Protocol/StateSnapshotDto.cs)为准。不要在应用里复制裁判逻辑。

在本机另一个终端启动测试平台，保留控制台。把示例输出写入本机临时目录，避免把对局记录放进源码。

```powershell
dotnet run -c Release --project server/src/SoloStone.Platform
```

```powershell
$demo = 'server/samples/SoloStone.Player'
$results = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
dotnet run -c Release --project $demo -- --probe 127.0.0.1:17890
dotnet run -c Release --project $demo -- --practice 127.0.0.1:17890 $results standard_casual
```

双进程示例使用同一 32 位 GUID、模式和局数，见[复现方法](TESTING.md)。Linux 可直接运行 `bash .ci/player-check.sh`，脚本会分配临时端口，校验依赖，启动两个独立玩家并比对三局结果和公开摘要。之后由运营进程逐局复算。

## 传输和协商

1. 在可信私网向对战区端口建立 TCP 连接。默认玩家端口为 17890。管理页端口 17889 不接受玩家。使用 UTF-8 编码的一行一个 JSON 对象，以 LF 结束，接收端也接受 CRLF。每行最多 1 MiB，最大嵌套深度 24。字段和枚举使用小写下划线命名。拒绝重复键、未知字段和数值枚举。
2. 请求外层包括 `protocol_version`、`type`、`request_id`、`version`、`payload`。进房后的操作还要携带 `match_id`。请求 ID 在当前座位内唯一，长 1 至 96，限英文字母、数字、横线、下划线和点。不要用 `system-` 开头。
3. 一个连接只运行一个接收循环，写入按整帧串行化。首条发送 `hello`，声明客户端构建标识与支持的一到十六个规则 ID。只展示 `hello_ack.ruleset_ids` 协商成功的交集。版本不符时停止进入对局，不能把新规则解释成旧补丁。

```json
{"protocol_version":3,"type":"hello","request_id":"hello-1","version":0,"payload":{"client_build":"sample-portable","ruleset_ids":["standard-violet-hold-2026-09","wild-violet-hold-2026-09"]}}
```

| 模式 | 规则 ID |
|---|---|
| `standard_casual`、`standard_ranked` | `standard-violet-hold-2026-09` |
| `wild_ranked` | `wild-violet-hold-2026-09` |
| `classic_casual` | `classic-2014-v1`，按平台实际可用数据启用 |

C# 的 `MatchClient.ConnectAsync` 提供回环与私网 TCP 实现。已建立的双向流可传给 `new JsonLineConnection(stream)`，再调用 `MatchClient.NegotiateAsync(transport, clientBuild, rulesets, token)`。也可实现 `IMatchTransport`，适配将来同时支持该传输的网关。连接交给会话管理，协商失败也会释放。现有服务端未开放 WebSocket 或公网 TLS 端口。

## 房间和对局

| 步骤 | 客户端请求和服务端反馈 |
|---|---|
| 列表 | `lobby` 携带空对象查询公开房间。用 `decks` 传 `mode` 获取合规预设和版本，附 `room_id` 时读取邀请房的实际规则。可用 `ping`、`pong` 检查连接 |
| 建房与加入 | `create_match` 传模式、玩家标识、显示名、英雄、牌表与规则 ID。普通房可附备选栏。公开房传 `listed_title`。加入方传 `join_match` 和目标 `match_id`。服务端发 `match_ready`、`room_info` 和本座位的状态 |
| 禁选 | 选择预设禁选或职业禁选时传空英雄和空牌表，收到 `draft_state` 后依次提交 `draft_move`，其中 `revision` 必须匹配，`deck_id` 为当前候选。职业禁选后各自传 `lock_deck`。双方都锁定才发牌 |
| 换牌 | `state_snapshot` 的 `legal_actions` 包含 `mulligan` 时才提交。传 `mulligan_entity_ids` 指出替换的实体，空列表全部保留。第一次确认仍可能是版本零。以快照和请求 ID 判断确认状态 |
| 行动 | 从当前 `legal_actions` 中选择一整条，原样生成 `action` 的载荷，位置从零开始。不可跨选项拼接目标、位置或分支。请求使用当前快照版本。同一时间只保留一个待确认操作 |
| 反馈 | `event_batch` 只含公共事件。用紧随其后的 `state_snapshot` 刷新视图。旁观对方操作时没有本座位的请求 ID。快照中的 `player_view.hand`、`choices` 和 `secrets` 属于自己。不要猜测对手未公开的内容 |
| 重试 | 如需重发同一操作，保持请求 ID、动作与原版本不变。成功的重复请求返回 `duplicate` 快照。收到 `stale_version` 后重新展示权威快照，禁止把旧动作自动套到新状态上 |
| 重连 | 仅在内存里保管 `match_ready.resume_token`。断线后重新协商，用原对局号发送 `resume_match`，载荷含 `resume_token` 和 `last_receipt`。补发记录标为恢复所得。对方掉线时收到 `peer_status`，按提示等候或认输 |
| 结束 | 以 `phase=finished` 的 `winner_seat` 与 `end_reason` 为准。释放会话。下一局使用新连接。应用退到后台后不要自动确认换牌或行动 |

玩家只保存遮掩后的 A、B、AB、BA 四组摘要，按修订号去重。导出的 JSONL 统一使用 UTF-8 无 BOM 和单个 LF 行尾。C# 可直接使用 `ProtocolJson.PlayerReceiptLine`，这样 Windows 和 Linux 可以逐字节比较同一份记录。收到未经遮掩的摘要、错误座位、版本倒退或事件断层应停止处理连接，避免持久化异常消息。运营人员可以独立核对玩家导出，见[牌序记录与核验](MATCH-LAB.md#牌序记录与核验)。

## 接入移动端之前

当前普通 TCP 和测试标识仅适合可信环境。上线前还需确认玩家身份、加密传输、会话恢复策略、限流、移动端弱网与后台切换、SDK 裁剪和平台权限。角色选择和合法操作可以用现有 DTO 直接实现。移动端自组套牌界面还需对接相同版本的合法卡池与构筑信息。Windows 的 F9 本机通道是专用显示适配器，移动端不依赖它。
