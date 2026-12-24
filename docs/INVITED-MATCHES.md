# 受邀联机和指定对战

## 安排两名玩家

1. 在内网打开管理台，选中两名玩家所在的对战区。请两人各自打开玩家端，填写昵称，在「好友约战」点「上线接收约战」，然后发给你各自的玩家编号。
2. 打开「指定对战」，按完整编号选择「座位 A」「座位 B」。两人无需互相收藏好友。选定对战模式。普通对局选择继承对战区规则，需要禁选时可加选职业或预设套牌禁选。
3. 点「发送对战邀请」。两人在各自的客户端选择套牌，分别点「确认准备」。先确认的一方保持等待，座位按运营方安排。双方确认后进入换牌或禁选。
4. 可在开局前点「取消邀约」。超过 90 秒、任一方拒绝或掉线、运营方修改规则均会结束本次邀请。重新发送前检查双方已上线、编号正确且空闲。
5. 开局后从「当前邀请和最近记录」进入对应对局。结束后在「对局回放」按对局编号查看、校验结果。邀请列表仅保留本次进程中的待处理记录和最近 100 条已结束记录，完整对局仍由对局日志管理。

### 接口与生命周期

参考 [FACEIT 定向邀请](https://support.faceit.com/hc/en-us/articles/17048701876892-Setup-Inviting-Teams)和 [Riot 赛事编码及结果关联](https://developer.riotgames.com/docs/lol#tournament-api)的组织方式。运营方指定人选，每位玩家在自己设备上确认，平台用对局编号关联结算。下表接口仅供内网管理台使用，均须提供 `X-Operator-Key`。

| 方法与路径 | 用途 |
|---|---|
| `GET /api/realms/{id}/pairings` | 查询已上线、支持指定对战的设备，获取可用模式及邀请状态 |
| `POST /api/realms/{id}/pairings` | 提交 `request_id`、`player_a`、`player_b`、`mode`，可附加 `rules` |
| `POST /api/realms/{id}/pairings/{pair}/cancel` | 取消待确认的邀请 |
| `POST /api/realms/{id}/matches/{match}/verify` | 用对局日志验证最终版本和公开摘要 |
| `POST /api/realms/{id}/matches/{match}/compare` | 使用 `text/plain` 提交玩家的遮掩记录，逐行与回放核对 |

新安排生成 32 个十六进制字符的无连字符 UUID 作为 `request_id`。网络重试要复用原请求与编号。记录保留期间，同一编号和同一请求会返回原结果，改用其他玩家或模式须换编号。收到 `match_id` 后以此查询对局，不能凭邀请或大厅事件认定胜负。

玩家使用 `hou-player-assignments1` 声明能力，主动上线后才能收到平台邀约。对战双方使用相同的 `challenge_notice`、`answer_challenge` 和 `match_ready` 消息。平台安排的通知带 `assigned`，用 `self_ready` 和 `other_ready` 表示各自确认状态，省略值为假。玩家主动发起的约战沿用原流程，发起时已确认自己的选择。两个入口共用同一组座位预留、规则校验、禁选、房间与回放逻辑。旧客户端可以继续使用原约战功能。

## 在内网构建受邀测试包

先按[离线构建](LAN-CI.md)准备 SDK、离线包源和已锁定的运行时。在干净的内网工作区执行下列命令，把示例域名替换为自己的 TLS 域名。构建不需要玩家测试码。

```sh
export HOU_TESTER_HOST=play.example.org
bash .ci/lan.sh tester platform-v0.9.0-preview.7
```

- `server/publish/release/SoloStone-Play.exe` 只预填测试站域名。玩家从该站更新，不会跳转到通用发行包。
- `server/publish/gateway/` 为内网 Linux x64 网关。把它和启动器分别放入不同的只读版本目录。不要把整个构建目录设成下载目录。
- `tester` 运行扫描、打包、校验及网关测试。正式交付前另在干净目录执行 `bash .ci/lan.sh ci`。通用公开构建会清除 `HOU_TESTER_HOST`，不会嵌入运营地址。

## 只转发玩家流量

在内网运行[对战区](SERVER-OPERATIONS.md)、下载网关和穿透客户端。公网侧只运行 HTTPS/WSS 反向代理和穿透服务端。两端的穿透控制通道使用独立认证和经过证书验证的加密连接。将穿透映射入口限制在公网机的回环接口，目标仅指向内网网关的回环端口。不要映射明文对战端口、管理台、原游戏、个人备份、日志、静态目录或控制面板。

1. 用系统随机源生成 12 字节的独立随机值，保存为 24 位十六进制单行文本。只让网关用户读取此文件。玩家码、穿透凭证、管理密钥须各自独立。邀请名单改变时更换玩家码，重启网关后会使旧网页会话失效。
2. 用 `sha256sum SoloStone-Play.exe` 的小写结果填入配置。路径全用绝对路径，域名不带协议或端口。下列各值均为占位示例。若对战区监听指定的内网 IP，`realm_address` 要填该地址。

```json
{
  "host": "play.example.org",
  "port": 17893,
  "download_kib_per_second": 800,
  "realm_address": "127.0.0.1",
  "realm_port": 17890,
  "ticket_file": "/srv/players/config/tester-pass",
  "player_file": "/srv/players/release/SoloStone-Play.exe",
  "player_digest": "REPLACE_WITH_LOWERCASE_SHA256"
}
```

3. `download_kib_per_second` 是所有下载共享的速率上限，单位为 KiB/s。可设为 64 至 102400，省略或设为 0 时不限制。小带宽出口应给对战预留余量。设置环境变量 `HOU_GATEWAY_CONFIG` 指向私有配置文件，使用独立低权限进程运行 `SoloStone.PlayerGateway`。仅监听 `127.0.0.1`，不要给网关管理密钥。将网关纳入服务管理器，配置自动重启和资源限制。
4. 在 HTTPS 网站上只代理下表路径。反向代理必须覆盖 `Host`、`X-Forwarded-Proto`（固定为 `https`）和 `X-Hou-Client`（客户端 IP），将 `housession` Cookie 值单独写到 `X-Hou-Session`。只传递必要的请求头，保留原始 `Origin`、表单类型、Range、If-Range、WebSocket 握手头和 `X-Hou-Access`。不要信任外部提供的内部会话头。关闭下载缓存和磁盘缓冲，不记录凭证、Cookie、表单内容和 WebSocket 载荷。
5. 启动后验证登录前下载和联机均返回 401，未列出的路径返回 404。用正确测试码登录，核对下载摘要及 Range 返回 206，最后从外部网络完成一局，比较双方记录与管理台回放。

| 路径 | 用途 |
|---|---|
| `GET /hs/` | 登录或下载页 |
| `POST /hs/access` | 表单字段 `code`，成功后设置限路径、8 小时的 Secure、HttpOnly、SameSite=Strict 会话 Cookie |
| `GET/HEAD /hs/download` | 仅下载已校验的启动器，支持断点续传 |
| `GET /hs/health` | 检查网关是否响应。对战区应另做协议握手检查 |
| `WSS /hs/play` | 玩家通过 `X-Hou-Access` 发送测试码，协商 `hou.match.v3` 子协议。客户端逐条发送不超过 64 KiB 的 UTF-8 JSON 文本帧消息 |

客户端通过 [WebSocketMatchTransport](../server/src/SoloStone.Server.Protocol/WebSocketMatchTransport.cs) 接入同一套[玩家协议](PLAYER-PROTOCOL.md)。测试码控制本批参与资格，玩家编号来自独立设备身份。不要将测试码放入 URL、命令行、日志、公开文档或仓库。
