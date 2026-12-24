# 炉石传说离线畅玩版 · 对战平台运维手册

## 首次部署与版本选择

GitHub 通用版使用回环地址作为玩家初始值，管理员必须提供实际可达的内网 IP 和玩家端口。服务器没有显示器时，按照下文启用独立玩家下载页和管理 HTTPS。管理密钥保存在运营主机之外的可信位置，向玩家仅分发程序和玩家端口。发布程序不能携带任何具体运营环境的密钥或配置。

支持好友约战的对战区会显示已上线人数和待处理邀请数。上线仅用于发现玩家和发送邀请，昵称可以重复，固定玩家编号用于区分设备身份。普通房间仍可用房间号加入。好友约战的邀请由服务端保存 90 秒，接收者验证身份并明确同意后才会建立私密对局。管理人员变更房规或暂停开房会取消该区待处理的邀请，已经开局的比赛继续使用原规则。维护前请等连接和房间清空，详情见下文。

本手册给搭建对战区、管理比赛与核验争议的运营人员使用。玩家优先从内网玩家页下载 `SoloStone-Start.exe` 或 `SoloStone-Play.exe`，也可以单独使用桌面玩家安装器。将服务器所在局域网 IP 和**玩家端口**告诉玩家，管理密钥只留在管理机。

## 无显示器的内网主机

本节的 `LAN_IP`、`LAN_SUBNET_CIDR` 和 `MANAGEMENT_PC_IP` 需要分别替换为服务器内网 IP、内网 CIDR 和管理电脑 IP。路径和版本都是示例。实际部署请使用构建一键包时选定的主机、端口与版本。主机上无需桌面和浏览器。

| 用途 | 示例地址 | 可见范围 |
|---|---|---|
| 获取完整包和轻量启动器 | `http://LAN_IP:17891/` | 已配置的局域网 |
| 程序历史版本 | `http://LAN_IP:17891/versions` | 只读、仅列玩家程序 |
| 游戏连接 | `LAN_IP:17890` | 玩家客户端使用的 TCP 端口 |
| 远程运营 | `https://LAN_IP:17892/` | 可信局域网或指定的管理电脑，仍需管理密钥 |
| 服务器本机管理 | `http://127.0.0.1:17889/` | 主机自身和经授权的 SSH 本地转发 |

### 首次配置

使用非管理员服务账户。选择空的安装目录，解压 Linux 平台包，确保 `platform/SoloStone.Platform` 能执行。设置一个独立的数据目录。全新用户目录可采用下面的布局。

```text
~/.local/share/solostone-lan/
  current/platform/              当前服务端程序
  data/                          配置和私有回放
  downloads/preview4/            只放此版本的玩家文件和校验清单
~/.config/solostone-lan/
  lan.json
  operator.key
  lan-cert.pem
  lan-tls.key
```

在准备好的空目录里用下面的命令生成本机密钥和示例证书。不要覆盖已有文件。管理密钥与证书私钥必须分开。生产环境请用管理员控制的受信任证书，证书的 SAN 须含实际服务 IP。

```bash
set -eu
umask 077
cfg="$HOME/.config/solostone-lan"
mkdir -p "$cfg"
cd "$cfg"
for f in operator.key lan-cert.pem lan-tls.key; do test ! -e "$f" && test ! -L "$f" || exit 1; done
openssl rand -hex -out operator.key 32
openssl req -x509 -newkey rsa:3072 -nodes -sha256 -days 365 \
  -subj /CN=LAN_IP -addext 'subjectAltName=IP:LAN_IP' \
  -addext 'extendedKeyUsage=serverAuth' -addext 'basicConstraints=critical,CA:FALSE' \
  -keyout lan-tls.key -out lan-cert.pem
chmod 600 operator.key lan-tls.key
openssl x509 -in lan-cert.pem -noout -fingerprint -sha256 -dates
```

将以下配置保存为 `lan.json`。所有文件路径都要换成实际绝对路径。若填写 `admin_addresses`，只允许其中的 IP 访问管理页。不要填空列表。省略该字段时，指定网段内的管理电脑均可打开登录页。

```json
{
  "address": "LAN_IP",
  "subnet": "LAN_SUBNET_CIDR",
  "public_port": 17891,
  "admin_https_port": 17892,
  "certificate": "/etc/solostone/lan-cert.pem",
  "certificate_key": "/etc/solostone/lan-tls.key",
  "player_directory": "/srv/solostone/downloads/preview4",
  "version": "platform-v0.9.0-preview.4",
  "realm": "primary",
  "admin_addresses": ["MANAGEMENT_PC_IP"],
  "history": []
}
```

把已验收的 `SoloStone-Start.exe`、`SoloStone-Play.exe`、`SoloStone-Player-Setup.exe`、`SoloStone-Sandbox-Setup.exe`、`SoloStone-Players-win-x64.zip` 和对应 `SHA256SUMS.txt` 放入玩家目录。保留程序名，禁止链接和重名摘要。单独的安装目录只放这五个下载件时，使用筛选后的五行清单。程序启动前逐项核对 SHA-256，文件缺失、摘要不符或证书与监听地址不匹配会拒绝启动。

### 开机自启与远程操作

以该用户创建 `~/.config/systemd/user/solostone-platform.service`。用户级服务依赖用户管理器持续运行，先通过 `loginctl show-user "$(id -u)" -p Linger` 确认，若未启用，需由主机管理员安排无人登录时的启动机制。也可以使用下文的系统级服务，两者只选一个。

```ini
[Unit]
Description=SoloStone private match platform
StartLimitIntervalSec=0

[Service]
WorkingDirectory=%h/.local/share/solostone-lan
Environment=SOLOSTONE_OPERATOR_KEY_FILE=%h/.config/solostone-lan/operator.key
Environment=SOLOSTONE_LAN_CONFIG=%h/.config/solostone-lan/lan.json
ExecStart=%h/.local/share/solostone-lan/current/platform/SoloStone.Platform --data %h/.local/share/solostone-lan/data --bind LAN_IP --port 17890 --admin-port 17889
UMask=0077
NoNewPrivileges=true
LimitCORE=0
Restart=always
RestartSec=15
TimeoutStopSec=60

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now solostone-platform
systemctl --user status solostone-platform --no-pager
curl --fail http://LAN_IP:17891/status.json
```

在管理电脑通过受信的内网通道取得管理密钥和证书指纹。**不要发送 TLS 私钥。** 用浏览器访问 HTTPS 管理地址，自签证书先通过独立渠道核对指纹，再在管理页输入管理密钥。下载页不提供管理 API，不能把玩家端口或下载端口填到管理页。密钥存放在权限受控的文件中，重启仍可登录。要撤销授权时，等对局结束后轮换文件中的密钥并重启服务。

### 版本存放和回退

每个发行版本使用单独、不可覆盖的目录。轻量启动器固定该版本完整包的路径、长度和摘要。版本切换时先把原 `version` 和 `player_directory` 登记为 `history` 中的一条记录，例如 `{"version":"platform-v0.9.0-preview.3","directory":"/srv/solostone/downloads/preview3"}`，再指定新版本。不要让不同版本指向会被替换的同一目录。

- `/versions.json` 只返回已登记的程序版本、文件大小、下载地址和摘要。支持按版本读取 `/versions/<版本号>/<文件名>`，支持 HTTP Range、ETag 和部分下载。主页的角色入口会使用同一个轻量启动器的不同下载文件名。
- 推荐把版本目录看作内网静态文件源。历史程序与历史引擎需要配套运行，下载旧版不会把现有对战区自动变成旧规则。个人原始归档、游戏引用、运营数据和密钥不能放到版本目录。这里不提供公网转发。
- 切换版本时先暂停开房并等现有对局结束。备份原配置和数据，用隔离目录验证候选，更新 `current` 和版本配置后重启。复核管理登录、状态、下载、玩家端口及旧版本的范围下载。异常时停新版本，用原程序和备份恢复。禁止删除还在向测试人员提供的历史版本。

## 1　先确定部署方式

| 场景 | 启动程序 | 玩家连接 | 管理页 |
|---|---|---|---|
| 同机双窗 | Windows 平台包中的 `01-Platform.cmd` | `127.0.0.1:17890` | `http://127.0.0.1:17889` |
| 多台 Windows 玩家 | Windows 平台包或 Linux x64 平台包 | 服务器局域网地址和对战区端口 | 服务器本机，或 SSH 转发 |
| 分开托管多个卡池 | 同一个平台新增对战区 | 每区单独端口 | 同一管理页 |
| 规则引擎构建不同 | 每套构建单独解压、单独进程和数据目录 | 各自的玩家端口 | 每进程单独管理端口 |
| 本机原生棋盘实验 | 私有构建的 `SoloStone.NativePlatform` | 同样的玩家协议与额外的棋盘公钥 | 管理界面与普通平台共用 |

对战端口使用明文 TCP，限本机或可信私网。平台只接受回环地址或具体的 RFC 1918 IPv4 地址，可用 Windows 的 `ipconfig` 或 Linux 的 `ip -br addr` 查看。不要监听所有网卡，不要在路由器上做公网端口映射。玩家身份和排名用于测试。公开运营前还需正式账号认证、传输保护、限流、权限审计与备份制度。

**运行命令前请把 `LAN_IP` 替换为服务器真实的局域网 IP，把 `SERVER_NAME` 替换为 SSH 主机名。** 第一轮可完全使用默认地址，不修改防火墙或游戏隔离设置。

## 2　下载、校验和解压

从项目私有 Release 下载对应平台包和 `SHA256SUMS.txt`。只在受信任的管理机上解压。包内含程序所需的 .NET 运行时。Windows 与 Linux 均为 x64。普通平台可以在没有游戏和战网的机器上运行。

### Windows

在下载目录打开 PowerShell，核对本次所用的一个文件。

```powershell
$file = 'SoloStone-Platform-win-x64.zip'
$expected = (Get-Content .\SHA256SUMS.txt | Where-Object { $_.EndsWith("  $file") }) -split '  '
if ($expected.Count -ne 2 -or (Get-FileHash $file -Algorithm SHA256).Hash -ne $expected[0]) { throw '文件校验失败' }
Expand-Archive -LiteralPath $file -DestinationPath .\SoloStone-Platform
Set-Location .\SoloStone-Platform
.\platform\SoloStone.Platform.exe --help
```

同机体验直接执行 `01-Platform.cmd`。首次搭建局域网区可明确指定数据目录和端口。保留控制台，按 Ctrl+C 正常退出。

```powershell
.\platform\SoloStone.Platform.exe --data "$env:LOCALAPPDATA\SoloStonePlatform-LAN" --bind LAN_IP --port 17890 --admin-port 17889 --open
```

### Ubuntu / Linux x64

```bash
grep '  SoloStone-Platform-linux-x64.tar.gz$' SHA256SUMS.txt | sha256sum --check -
mkdir -p "$HOME/solostone/live"
tar -xzf SoloStone-Platform-linux-x64.tar.gz -C "$HOME/solostone/live"
cd "$HOME/solostone/live"
./platform/SoloStone.Platform --help
umask 077
./platform/SoloStone.Platform --data "$HOME/.local/share/SoloStonePlatform" \
  --bind LAN_IP --port 17890 --admin-port 17889
```

如执行位在复制时丢失，为当前账号恢复 `chmod u+x platform/SoloStone.Platform platform/SoloStone.Server.Host`。使用独立的非管理员账号运行，保证它能读程序目录、写数据目录。程序目录可以替换，数据目录单独保留。

## 3　认识启动输出与配置

启动成功后控制台会列出本机管理地址、每个对战区的标识和监听地址。预期至少有一行类似 `primary  LAN_IP:17890`。管理页能打开并不代表每个区都成功监听，请逐个检查。

| 参数 | 默认值 | 用途 |
|---|---|---|
| `--data` | Windows 为 `%LOCALAPPDATA%\SoloStonePlatform`，Linux 在当前用户的本地应用数据目录下 | 保存配置、锁与私有回放。一个目录仅供一个运行中的进程 |
| `--admin-port` | 17889 | 管理 HTTP 只绑定 127.0.0.1。建议固定端口 |
| `--bind` | 127.0.0.1 | 首次建立主对战区时使用的 IP |
| `--port` | 17890 | 首次建立主对战区时使用的 TCP 端口 |
| `--open` | 默认关闭 | 启动时通过一次性本机链接打开管理页，有效期一分钟 |
| `--help` | 无 | 打印参数并退出 |
| `SOLOSTONE_CLASSIC_MATCH_CACHE` | 用户本机应用数据目录下的 `SoloStoneMatchLab/classic/classic-v2.xml` | 指向运营人员本机生成的兼容经典数据。缺失时不能启用经典卡池 |
| `SOLOSTONE_OPERATOR_KEY_FILE` | 默认未设置 | 后台服务专用。指定绝对路径读取 64 位十六进制随机管理密钥。设置后不再在控制台打印密钥 |

**已有 `platform.json` 时，平台按其中的配置启动。** 修改启动命令中的 `--bind` 或 `--port` 不会覆盖已经保存的区。优先在管理台新增对战区。端口 0 仅适合自动化测试，由系统随机分配。默认的本机管理页使用 `127.0.0.1`。远程管理使用前文单独配置的 HTTPS 地址和端口。

## 4　无人值守的 Linux 服务

下面的 systemd 示例需要管理员先准备名为 `solostone` 的服务账号，并将解压后的 `platform` 目录放在 `/opt/solostone/current/`。先以前台方式确认包能启动。将以下内容保存为 `/etc/systemd/system/solostone-platform.service`，根据实际网卡地址修改 `--bind`。

```ini
[Unit]
Description=SoloStone private match platform
Wants=network-online.target
After=network-online.target

[Service]
Type=simple
User=solostone
Group=solostone
WorkingDirectory=/opt/solostone/current
StateDirectory=solostone
StateDirectoryMode=0700
RuntimeDirectory=solostone
RuntimeDirectoryMode=0700
UMask=0077
Environment=SOLOSTONE_OPERATOR_KEY_FILE=/run/solostone/operator.key
ExecStartPre=/usr/bin/openssl rand -hex -out /run/solostone/operator.key 32
ExecStart=/opt/solostone/current/platform/SoloStone.Platform --data /var/lib/solostone --bind LAN_IP --port 17890 --admin-port 17889
NoNewPrivileges=true
PrivateTmp=true
Restart=on-failure
RestartSec=10

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now solostone-platform
sudo systemctl status solostone-platform --no-pager
sudo journalctl -u solostone-platform -n 30 --no-pager
```

每次启动都会生成新密钥。仅授权管理人员可在私密终端查看 `/run/solostone/operator.key`。文件应为普通文件，权限 0600 或 0400。请勿复制进发布包、Shell 历史、命令行参数、工单或共享日志。若希望使用自行保管的密钥，可删除该单元的生成步骤，将变量指向由运营方管理的文件。更新文件后需要重启服务。

从管理员电脑使用 SSH 本机端口转发，在该电脑访问 `http://127.0.0.1:17889`。

```bash
ssh -N -L 127.0.0.1:17889:127.0.0.1:17889 operator@SERVER_NAME
```

如果管理员电脑本地已占用 17889，可改用 `-L 127.0.0.1:18889:127.0.0.1:17889`，浏览器访问 18889。管理页的「锁定控制台」清除当前页面会话。控制台本身和密钥文件仍需限制访问。

## 5　建立多个版本、设置房规

1. 管理台点击「新增对战区」。填写唯一标识、显示名、监听 IP 和空闲端口。标识长 1 到 32 位，使用小写英文字母、数字、下划线或短横线。最多 24 个区。重连窗口为 0 到 600 秒，默认 45 秒。
2. 从运行中的平台实际列出的规则版本中勾选。可建立标准区、狂野区和经典区。分别告知玩家使用哪个地址。
3. 在「对战区规则」中搜索卡牌、职业或预设套牌，选定后保存。平台禁用项对新房强制生效。房主只可在平台规则上进一步收紧。保存后不要用原来的房间验证新规则。
4. 预设禁选和职业禁选互斥。可用候选至少有四个。双方按 A 禁、B 禁、B 选、A 选进行。职业禁选后双方各自提交并锁定合规套牌。
5. 一人验收时使用不公开且无禁选的普通房，启用「平台陪练」。陪练不计入天梯。

| 规则 ID | 对应模式 |
|---|---|
| `standard-violet-hold-2026-09` | 标准普通、标准天梯 |
| `wild-violet-hold-2026-09` | 狂野天梯 |
| `classic-2014-v1` | 经典普通，需经典缓存 |

客户端本体版本与平台规则 ID 是两项独立信息。保存旧游戏目录只能保留对应的展示环境。要复算某个历史补丁，还需要对应的服务端构建和数据。不同引擎快照分目录运行，每个进程选不同的管理端口和玩家端口。现有平台不会在运行中把一局比赛迁移到其他引擎。

## 6　上线前最小验收

1. 管理端检查对战区处于运行中且允许创建房间。Windows 玩家机运行 `Test-NetConnection LAN_IP -Port 17890`，查看 `TcpTestSucceeded`。Linux 主机可用 `ss -ltn` 检查监听。只在可信网段按需放行玩家端口。
2. 分别用 A 和 B 连接。两端自组不同套牌并完成换牌、出牌、结束回合、认输或正常胜负。记录房间号和双方看到的最终版本。
3. 保持程序运行，暂停一端网络再恢复。确认在重连窗口内回到原座位。关闭整个玩家进程会失去仅在内存中的恢复凭据。
4. 检查玩家端只有自己的手牌，牌序 A、B、AB、BA 四组中 SHA-256、MD5 和盐均只显示前半部分。运营台切换「显示完整牌序」「隐藏敏感信息」，核对相同修订号的前缀。
5. 在「对局回放」中重算比赛，分别核对两端导出的公开记录。结合对局号、修订号与回放核验，不能仅凭摘要证明随机源公平。

## 7　回放、存储、备份和回退

数据目录下的 `platform.json` 为分区配置，`.platform.lock` 用于互斥。私有回放位于 `matches/<区标识>/<无横线对局号>.jsonl`。里面可能包含玩家标识、种子、双方提交的牌表以及用于核对牌序的私有值。不要把回放文件交给玩家。玩家本机只需保留自己导出的遮掩 JSONL。

```powershell
.\platform\SoloStone.Server.Host.exe --verify MATCH.jsonl --receipts PLAYER.jsonl
.\platform\SoloStone.Server.Host.exe --standings MATCH_DIRECTORY
```

```bash
./platform/SoloStone.Server.Host --verify MATCH.jsonl --receipts PLAYER.jsonl
./platform/SoloStone.Server.Host --standings MATCH_DIRECTORY
```

- 成功时可看到 `RECEIPTS VERIFIED` 和 `VERIFIED`。天梯按模式分别统计。回放页显示最近 100 条，磁盘文件需要运营人员自行安排保留期。
- 维护时先「暂停开房」，等活动对局结束，依次停止各区。前台按 Ctrl+C，systemd 使用 `sudo systemctl stop solostone-platform`。已有等待房间约 15 分钟过期，游戏内每次接受动作后重新计算约 60 分钟的活跃期。
- 停机后备份完整数据目录和该版本的程序压缩包、摘要文件、规则缓存与版本信息。限制读取权限。运行中的比赛只能靠原进程恢复，服务重启不会自动接续中断局。
- 在新目录解压新版本，用备用端口、独立的测试数据副本验证。保留旧版本及原目录。回退时停掉新进程，恢复同一批次的程序和数据，在原端口重新启动并验证一局已结束的回放。
- 进程异常退出后，先确认没有实例占用数据目录。不要为绕过互斥锁而删除运行中的锁文件。

## 8　问题定位

| 现象 | 优先检查 |
|---|---|
| 浏览器 401 或密钥无效 | 使用当前进程的密钥。服务重启会轮换默认密钥。不要把棋盘公钥填到运营台 |
| 浏览器 403 | 本机访问使用 127.0.0.1 和原端口。远程访问核对 HTTPS、IP、端口、子网和管理电脑白名单 |
| 找不到管理密钥 | 交互控制台默认打印。若把控制台重定向到文件，程序不会打印密钥，后台服务改用密钥文件 |
| `operator_key_file_permissions` | 由服务用户持有密钥文件，去掉组和其他用户的读写权限 |
| `bind_failed` 或区启动失败 | 核对 IP 属于本机、端口空闲、规则存在、磁盘可写。重启后优先查已保存的配置 |
| 看不到公共房间 | 核对双方使用同一个对战端口和规则，房主已勾选公开，尚未有第二名玩家加入 |
| 无法组牌或 `ruleset_mismatch` | 核对双方版本和引擎构建、卡池、禁用项、预设禁选。经典还需检查本地数据缓存 |
| `active_rooms` | 等待未完成对局或等待房关闭后，再停止该区 |
| `wrong_engine_or_data` | 使用生成该对局时的原引擎和规则数据进行回放 |
| `incomplete_match` | 中断记录未形成完整终局，禁止当作已结算比赛发放结果 |
| `receipt_mismatch` | 核对是否同一对局、导出是否完整，记录异常修订号。保留双方原件，避免覆盖 |
| `storage_unavailable` | 检查剩余空间、进程账号权限及目录是否被其他进程独占 |

问题反馈应包含程序版本、规则 ID、对战区、对局号、出现问题的回合和重现步骤。不要在公开讨论中附上登录密钥、控制台截图、原始客户端、存档或私有日志。
