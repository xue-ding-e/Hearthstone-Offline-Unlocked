# 炉石传说离线畅玩版 · 内网构建与交付

开发机只编辑、提交和接收成品。**内网 Git、构建节点和成品存储都在局域网**。构建使用指定提交的源码、预置工具链、NuGet 包和已经核对过的单机程序输入包。运行时不需要 CNB、GitHub、Docker Hub、外网 DNS、托管 Runner 或个人访问令牌。仓库提供构建命令和成品检查。Git 接收钩子、队列、隔离环境和最终归档由构建机管理者独立维护。

受邀测试包与内网玩家网关使用 [tester 任务](INVITED-MATCHES.md#在内网构建受邀测试包)。

## 从一个已准备的工作目录开始

下面的命令只在内网 Linux 构建节点的临时工作区运行。先把工具和离线依赖放在内网，只读提供原始单机输入包。每项独立任务都要从同一提交创建自己的目录，切勿在开发者的游戏安装目录或长期工作树上运行打包。

```bash
export SOLOSTONE_SANDBOX_BUNDLE=/inputs/HOU-OfflineRuntime-0.9.0-preview.7.zip
export NUGET_PACKAGES=/work/nuget
export SOLOSTONE_TEST_JOBS=2
bash .ci/lan.sh doctor
bash .ci/lan.sh check
bash .ci/lan.sh verify server/publish/release
```

`check` 做源码扫描、试打包、安装器自检和产物检查。**正式发布还要有同一提交的全量 CI 成功记录**。没有独立调度器时，可在全新目录一次执行下面的命令。版本号用本次内网标签替换。

```bash
export SOLOSTONE_LAN_ENDPOINT="${LAN_IP:?请先指定局域网 IP}:17890"  # 替换为玩家实际连接的内网地址
export SOLOSTONE_DOWNLOAD_PORT=17891
bash .ci/lan.sh release platform-v0.9.0-preview.7
```

## 公开发行与内网版分离

在新工作区运行 `bash .ci/lan.sh public platform-v0.9.0-preview.7`。入口会执行完整 CI，强制将**公开程序的默认地址**设为回环地址，移除私有下载配置，并且不生成绑定内网版本目录的轻量下载器。输出 11 件文件，其中 7 个程序有独立摘要。把程序运行输入包 `HOU-OfflineRuntime-0.9.0-preview.7.zip` 和[对应清单](../.ci/offline-runtime.json)一起保留。它包含自研二进制和加载器，不含游戏本体。

公开制品实际发布前，须在持有者受信设备核对输出、源代码和本机游戏验收记录。安装器 Windows 桌面集成测试可在 Linux 编译，在 Windows 桌面执行。只有个人验收机使用游戏引用。仓库不会通过托管流水线自动上传任何文件。

## 命令与分工

| 命令 | 实际工作 | 适合的触发方式 |
|---|---|---|
| `doctor` | 检查工具、SDK、包目录、输入 ZIP 与版本清单。不会证明每一个 NuGet 包都完整 | 新镜像或依赖变更后 |
| `scan` | 严格源码扫描，使用仓库的公开规则 | 受信任分支的独立扫描 |
| `test` | 用 `python3 tests/run.py --ci` 调度全部无本体套件，跳过套件会失败 | 单机整批验证 |
| `test 1/3`、`test 2/3`、`test 3/3` | 同一套件按耗时权重分片。需要跑齐三个分片 | 多个隔离工作区并行 |
| `accept` | 管理权限及分区、192 局真实规则对战与回放、独立协议玩家、Linux 发布边界 | 与分片并行的服务端验收 |
| `ci` | 顺序执行扫描、全部无本体套件、服务端验收 | 内网分支推送 |
| `private-tools` | 构建私人归档工具，使用临时生成的模拟文件测试解包和校验，输出 11 个程序文件。不读取游戏和个人归档 | 需要刷新自用离线测试包时 |
| `check` | 扫描并打包玩家、平台和单机程序。未传平台地址时保留原十文件合同 | 开发候选包 |
| `tag platform-vX.Y.Z` | 校验标签格式、扫描、打包和验收。宿主机仍需核对同一提交的 CI 结果 | 已有独立 CI 门禁的内网标签 |
| `public platform-vX.Y.Z` | 在隔离节点运行完整验证，构建默认回环地址的通用程序 | 公开版本候选 |
| `release platform-vX.Y.Z` | 从同一份源码运行全量 CI、组包和验收。任一步失败即返回非零 | 无独立门禁时的内网标签 |
| `verify [目录]` | 仅解析成品，核对结构、摘要和内嵌 ZIP，不启动文件 | 宿主机归档前复核 |

参数错误、缺少依赖、摘要不符或测试失败均以非零状态结束。外层脚本使用 `set -euo pipefail`，记录退出码。只看到输出目录、收到 SSH 请求回执或收到 Git 推送成功提示都不代表构建成功。分支试包和标签候选都只写入 `server/publish/release/`，不会自动部署服务、推送远端或覆盖已有成品。

## 自用客户端的离线 E2E

正式构建机无需挂载个人客户端或存档。单独使用 `bash .ci/lan.sh private-tools` 生成 `server/private/kit-tools`，把整个工具目录连同同一份源码和已验收的内网程序发行目录放到持有个人归档的机器。工具任务会运行 Mono 的模拟解压回归，临时编译的模拟版本不会进入交付目录。

在私有磁盘上把已有的 `.ssclient`、同名 `.sha256` 与程序合并一次。下面四个路径由受信任的本地环境指定，输出目录必须是仓库外的新目录。工具必须来自 `--revision` 对应的完整 Git 提交。PowerShell 示例使用当前提交，使用归档源码时请直接传入构建时记录的完整提交号。

```powershell
python installer/private_kit.py assemble --snapshot $env:SOLOSTONE_SNAPSHOT --release $env:SOLOSTONE_RELEASE_DIR --tools $env:SOLOSTONE_KIT_TOOLS --out $env:SOLOSTONE_PRIVATE_KIT --revision (git rev-parse HEAD)
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
pwsh -NoProfile -File .ci/private-e2e.ps1 -Mode Verify
```

Linux 可以使用 `python3 installer/private_kit.py verify "$ARCHIVE"` 校验 ZIP64 内的每个文件，无需展开。已安装 Mono 及 PowerShell 的 Linux 节点也可以运行上面的 Verify 步骤，验证正式解包程序。Linux 的验证无法证明 Windows 游戏启动成功。

将交付目录的五个文件放入一台有交互桌面的 Windows 私有测试机。让测试机本地保留 `ready-*` 和工作副本作为跨作业缓存。常规任务只需设置 `SOLOSTONE_PRIVATE_KIT` 指向外层交付目录，再执行下列命令。不要把目录上传为公共缓存或 CI 产物。每个构建版本和每个用户都应该有自己的工作目录。

```powershell
pwsh -NoProfile -File .ci/private-e2e.ps1 -Mode Smoke
```

首次验证或重装可用 `-Mode Prepare`。Smoke 要求实际进程、窗口响应、插件和存档选择界面均通过，随后正常退出。只收集退出码及成功标记。手动运行或双人联机测试在另一个目录执行，详见[离线测试包说明](../installer/SoloStone.PrivateKit/README.zh-CN.md)。保留每个历史版本的五个交付文件及源版本记录，私有版本包和运营平台发布目录各自独立。

游戏验收支持 `-Mode Smoke-Unlocked`。它要求独立空白工作副本，检查全解锁、金色优先和自动进入主界面。主页持续空闲十秒并正常退出后，本轮自动生成的资料移动到该副本的 `smoke-history`。检测到已有进度会直接停止。程序版更新可以使用 `installer/private_kit.py assemble --reuse` 复用先前已经解压的原始资源，每个版本有独立运行副本。

原始写入器互操作性检查分两步。无游戏节点执行 `dotnet run -c Release --project server/tests/SoloStone.Server.Rules.Tests -- --deck-vectors OUTPUT.json`。在 Windows 上执行 `powershell.exe -NoProfile -File tools/verify_deckstrings.ps1 -Client GAME_DIRECTORY -Vectors OUTPUT.json`，逐行比较原始版本写出的裸代码。工具只使用项目数据生成的输入，结果仅记录汇总。

### F6 和 F9 的真实窗口验收

在 Windows 私人验收目录启动已安装的畅玩版并等待主界面，使用一次性测试资料。测试入口检查正在运行的游戏必须是指定副本。将 `HOU_PRIVATE_COPY` 指向该版本的 `work/SoloStoneMods`，不要选择玩家日常使用的目录。在 Windows 上执行以下命令，或者在 Linux 上构建同一项目，再把纯测试程序集交给装有 .NET 10 Windows Desktop 的验收机运行。

```powershell
dotnet run -c Release --project server/tests/SoloStone.MatchLab.Tests -- --linked-window
```

测试会在回环网络启动两个临时席位并创建一次性身份。看到 `LIVE_FIXTURE_READY` 后，在真实游戏按 F6 和向右键选中一套标准牌，按 D 将其提交给桌面端。两名测试玩家会发起并接受定向邀请。等到 `LIVE_MULLIGAN_READY` 后按 F9，在真实游戏中用回车确认换牌。余下操作由测试客户端完成，并比对服务端实际收到的牌表、两端结算与私有回放。普通无游戏 CI 不执行这项交互验收。

## 离线节点的依赖

| 项目 | 准备与校验 |
|---|---|
| 工具链 | Linux x64、Bash、Git、Python 3.10+、`global.json` 锁定的 .NET SDK 10.0.402、PowerShell 7.4+。全量测试需要 Mono。root 容器还需要 `setpriv`。独立玩家检查用到 diff、awk、grep、mktemp 与 Linux 回环网络 |
| NuGet | 推荐从可信只读缓存复制到作业专用的 `NUGET_PACKAGES`。也可把 `SOLOSTONE_NUGET_FEED` 设置为本机只读 .nupkg 源的绝对路径，给每次作业独立的可写包目录。包含 Windows 桌面引用包、Windows 与 Linux x64 的运行时和宿主包、.NET Framework 4.8 引用包及测试依赖 |
| 增强版输入包 | 顶层版本、提交和摘要来自 [offline-runtime.json](../.ci/offline-runtime.json)。`SOLOSTONE_SANDBOX_BUNDLE` 设为包的绝对文件路径。兼容入口可在作业根目录提供同名文件。普通 CI 分片不需要它 |
| 规则引擎 | `rules_sha256`、`plugin_sha256` 和 `launcher_sha256` 固定单机规则、插件和启动器。打包时从源码复编 Debug netstandard2.1 规则引擎并比对。平台和桌面应用则使用同一源码的 .NET 10 版本。更换步骤见[开发说明](PLATFORM-DEVELOPMENT.md#只更新规则引擎) |
| 输出及资源 | 预留独立可写工作区、临时盘和成品目录。共享机器先用单作业 2 个逻辑核、8 GiB 上限，观察当前负载再增加并行度。多路并发应同时限制 CPU、磁盘写入和作业数。可用 `SOLOSTONE_TEST_TIMEOUT_SECONDS` 调整单次套件执行上限，默认 7200 秒 |

**运行输入包与玩家分发包不能互换。** 原始输入含已验证的离线启动器、插件、加载器和原始规则引擎。最终分发包会按当前源码复核规则 DLL 并加入说明和脚本，摘要因此不同。把两个文件分开放在 `inputs/runtime-v.../` 和 `releases/platform-v.../`。用输入清单的完整 SHA-256 选择原件。不要把上次分发件回填为原始输入，也不要为了通过校验修改摘要。

离线运行的包缓存不应包含个人 NuGet 配置、源密码、开发证书、SSH 私钥或浏览器凭据。构建脚本会创建仅指向本地目录的 NuGet 配置并关闭遥测。可在启动任务前把预置缓存复制到临时盘，构建期间缺包就补齐下一个内网依赖快照，不在任务中回退访问公网。

## 内网 Git 与发布流程

1. 在受控主机的裸仓库接收分支或版本标签。由宿主机自己的 `post-receive` 记录旧提交、新提交和完整引用名，快速入队。拒绝删除事件、无关分支和异常标签。解析附注标签时取它实际指向的 commit。构建按收到的完整 SHA 解包，不能稍后再取移动后的分支头。
2. 工作区、进程、日志和缓存写入按作业隔离。宿主机核对提交存在和分支权限。构建容器仅拿到自己的源码副本、只读输入和临时写入空间。Docker 使用本地固定镜像和 `--pull=never --network=none`，保留容器内部回环。不给容器宿主 Docker 套接字、SSH 数据目录、原始游戏、其他工作树或部署凭据。
3. 普通提交可生成 `check` 候选包，另行运行 `ci` 或扫描、三个分片和 `accept`。相同提交和同一测试集的成功结果可以关联版本标签。失败的结果只保留日志，不能当成同标签已发布。分片并发时每个任务使用独立副本，避免共用 obj 或更新同一个 NuGet 缓存。
4. 正式归档前，宿主机用受信任的校验器独立检查目录和版本。记录 Git 提交、版本、任务退出状态、SDK 与基础输入摘要、构建机镜像标识和每个分发程序的摘要。构建容器不能改写可信检查程序或上一次的发布目录。托管脚本以宿主权限运行时，禁止直接执行推送中提供的宿主脚本。
5. 在成品卷的临时目录校验通过后，原子改名到未占用的 `releases/<标签>/`。已存在同名版本应保留，重新发包递增预览号。保留上一版及其依赖和数据备份。任何发布都不自动启动、更新或重启对战区。

### 交付清单

正式 `release` 需要 `SOLOSTONE_LAN_ENDPOINT`，输出 12 个文件。`SOLOSTONE_DOWNLOAD_PORT` 缺省为 17891，不能等于玩家端口。`check` 不传地址时仍输出 10 个文件，设置地址后增加完整包，另设 `SOLOSTONE_RELEASE_TAG` 时增加绑定版本的轻量启动器。宿主机按对应文件集合进行白名单核验。通用技能的十文件示例适用于不带地址的 `check`，不要用该模板直接验收 12 件正式发行物。

- 玩家优先下载 `SoloStone-Play.exe`，或用 `SoloStone-Start.exe` 首次取回锁定版本。内嵌的地址是玩家地址，不写入管理密钥。
- 仅联机的玩家获取 `SoloStone-Player-Setup.exe` 或 `SoloStone-Players-win-x64.zip`。
- 单机测试者获取 `SoloStone-Sandbox-Setup.exe` 或 `SoloStone-Sandbox-win-x64.zip`，使用自己的原版客户端或私人归档。
- 运营人员按系统选择 `SoloStone-Platform-win-x64.zip` 或 `SoloStone-Platform-linux-x64.tar.gz`。
- 另有 `SHA256SUMS.txt`、`TESTER-START.md`、`SERVER-OPERATIONS.md` 和 `OFFLINE-VERSIONS.md`。正式清单记录八份程序的摘要，三份指南与当前源码逐字节核对。

## 失败定位

- **输入摘要不同**。核对当前标签的原始 ZIP，确认没有误用正式发行包。不要将个人版本归档当作运行时。
- **找不到 SDK 或 NuGet 包**。对照 `global.json` 和离线缓存清单，检查 Linux、Windows 两份发布目标。预检通过后仍需实际断网试打包。
- **磁盘等待高**。先减少并发。192 局对战会逐步落盘核对回放，建议在隔离容器里使用容量足够的临时内存盘，例如 `--tmpfs /tmp:rw,nosuid,nodev,size=4g,mode=1777`，把 `TMPDIR` 指向这里。内存盘的实际占用计入容器内存，注意预留编译器和运行时空间。先将需要留存的脱敏验收结果写回成品卷，再清理容器。正式运营数据仍须持久化。不要调整其他服务的挂载或关闭生产写入校验。
- **看起来卡住**。检查分片每分钟输出的耗时和日志大小、容器状态与 CPU 时间。长引擎测试可能数分钟不输出。管理器失联后先查原作业身份和退出码，不能盲目重复提交。
- **需要验证游戏内表现**。在测试人员的适配环境单独进行。离线构建、程序包校验和协议对局不能替代两台实机的拖牌及动画检查。
