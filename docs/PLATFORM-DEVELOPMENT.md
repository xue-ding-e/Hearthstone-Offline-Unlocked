# 对战平台开发与交付

玩家测试先看[测试指南](TESTER-START.md)。多区运营、房规和回放见[平台操作手册](MATCH-LAB.md)。移动端开发参考[玩家协议](PLAYER-PROTOCOL.md)。

## 工作区

工作区共用一份规则代码。当前开发线为 `feature/platform`，新工作从这条分支创建命名分支。内网构建只接收选定的源码提交和已核验的依赖。保留原有私有远端和上游记录，日常开发不使用外部构建服务。

| 组成部分 | 开发位置 | 运行边界 |
|---|---|---|
| 规则与事实 | `engine/`、`facts/`、`data/` | 同一引擎构建用于执行规则和回放 |
| 中央平台 | `server/src/SoloStone.Platform`、`SoloStone.Server.Host`、`SoloStone.Server.Core` | 维护版本、房间、动作、存档与私有审计数据 |
| 玩家协议 | `server/src/SoloStone.Server.Protocol` | 不依赖桌面 UI、引擎、运营端和游戏程序 |
| 玩家窗口 | `server/src/SoloStone.MatchLab` | 本地组牌、选动作、保存遮掩摘要，通过玩家连接访问平台 |
| 独立玩家示例 | `server/samples/SoloStone.Player` | 验证最小接入依赖和跨进程比赛 |
| 游戏及隔离启动器 | `plugin/`、`installer/` | 单机与本机显示。仅增强副本可选 F9、F10 |
| 私有棋盘投影 | `server/native/` | 本人游戏引用在本机编译，严禁复制进普通发布包 |
| 共享代码 | `shared/DeckProof`、`shared/MatchLink`、`shared/MatchPractice` | 牌序、单座位文件交换和陪练选择 |

## 内网提交、验证和交付

当前工作流使用局域网内的 Git 接收端、构建机和成品目录。详细配置和错误处理见[内网构建手册](LAN-CI.md)。原托管平台的 YAML 保存在 `.ci/examples/hosted/`，仅作历史参考。托管平台的历史副本不会因本地提交自动更新。

1. 在功能分支确认差异、提交邮箱和源码边界。Git 仓库只保存源码、工具和文档。不要发送游戏本体、官方依赖、个人目录、存档或运营数据。
2. 由内网接收端提供仓库地址并确认目标属于局域网。显式指定内网远端和分支。没有配置内网接收端时，保留本地提交，向隔离的构建机交付这一提交的干净源码树。
3. 构建机以精确 SHA 运行验证。可以在开发分支的试包完成后继续开发，按原提交跟踪结果。正式归档前必须核对同一提交的全量测试和包摘要。
4. 用户只需取得角色对应的程序和手册。不要分发构建输入或验收数据。服务端配置、私有网络和版本回退见[运维手册](SERVER-OPERATIONS.md)。

## 自动发布

在准备好的离线节点上执行以下命令。输入文件路径和版本号按内网实际配置填写。正式运行使用新的临时工作目录，原有成品保留。

```bash
export SOLOSTONE_SANDBOX_BUNDLE=/inputs/HOU-OfflineRuntime-0.9.0-preview.7.zip
export NUGET_PACKAGES=/work/nuget
bash .ci/lan.sh doctor
export SOLOSTONE_LAN_ENDPOINT="${LAN_IP:?请先指定局域网 IP}:17890"  # 改为实际对战地址
export SOLOSTONE_DOWNLOAD_PORT=17891
bash .ci/lan.sh release platform-v0.9.0-preview.7
```

成品写入 `server/publish/release/`。归档由内网构建机负责。测试复用仓库原有 C# 逻辑，Python 用于调度、源码扫描和制品完整性校验。分片长时间无输出时按[共享节点性能说明](TESTING.md#performance-checks-on-shared-runners)区分计时波动、规则异常和缺失依赖。功能断言一律保留。

要公开分发时，在另一个干净工作区用 `bash .ci/lan.sh public platform-v0.9.0-preview.7`。这个入口固定回环地址且不会生成内网轻量引导器。不要把内网成品改名后当作公开版。

### 更新单机程序依赖

当前运行包生成步骤见[上游同步与运行组件维护](FORK-MAINTENANCE.md)。完整运行输入由 `installer/compose_runtime.py` 生成，清单分别核对插件、规则和启动器。以下步骤也适用于首次从上游安装器引入一份新的加载器基线。

1. 在干净的已提交分支上按 [Windows 打包说明](BUILDING.md) 生成单机程序目录。为每一版分配新版本号。保留上一版可回退的包。
2. 使用 `./server/Pack-Lab.ps1 -SandboxApp PROG_DIR/app -OutDir EMPTY_DIRECTORY`，检查生成的 `SoloStone-Sandbox-win-x64.zip`。只允许启动器、自研插件、对应加载器与运行依赖、许可和说明。不要把游戏目录、个人备份、调试目录或带有本机引用的服务端目录当作打包输入。
3. 将经过核验的原始 ZIP 按版本放到受控的内网只读依赖目录，保留源提交、构建版本和完整 SHA-256。运行时标签只用于定位依赖。
4. 更新 `.ci/offline-runtime.json` 的原始输入版本、标签、源码提交和 SHA-256。先试打包，再用同一提交跑全量测试。分发件会重建当前规则并附上当前脚本、指南，不能作为下一次构建的原件。
5. 检查内网正式目录的两份安装器、四份压缩包、完整懒人包、轻量启动器、三份文档和 `SHA256SUMS.txt`。在 Windows 上分别以 `--self-test` 运行两份安装器，在 Linux 解包后确认可执行位与服务启动。切勿在发行包中补入本机游戏文件。

### 只更新规则引擎

当启动器、插件、公共接口和加载器均未变更时，可以保留已验证的单机输入包，并独立构建规则引擎。先比较旧源码在目标构建机上生成的 `SabberStoneCore.dll` 和输入包内同名文件，SHA-256 必须一致。再验证新源码的游戏规则、回放和快照。

在仓库根目录使用 `global.json` 指定的 SDK。以下为临时输出目录中的构建命令。

```powershell
dotnet build engine/SabberStoneCore/SabberStoneCore.csproj -c Debug -f netstandard2.1 `
    -p:EngineSource=true -p:Installer=true -p:NuGetAudit=false -p:DebugType=none `
    -p:DebugSymbols=false -p:Deterministic=true "-p:PathMap=$PWD=/_/" --artifacts-path OUTPUT
Get-FileHash OUTPUT/bin/SabberStoneCore/debug_netstandard2.1/SabberStoneCore.dll -Algorithm SHA256
```

当前版本重新组合一份新的程序输入包，核对侧面的规则摘要和源码标签。历史 `engine` 字段仅为较老的输入包保留。升级涉及插件接口、游戏引用、加载器或启动器时，还需要在 Windows 上做兼容性测试。

## 游戏环境与发布

完整客户端测试、私有棋盘和真人拖牌只在具备对应环境的机器上做。CI 不接收这些文件。使用 [Build-Lab 和 Pack-Lab](../server/README.md#打包和验证) 从干净的构建目录生成按角色分离的包。所有压缩包都附带指南，输出根目录生成 `SHA256SUMS.txt`。发布前应实际解压，在目标系统检查启动和对局回放。打包器遇到不认识的文件、链接、客户端库或私有日志会停止。

- 整个 `server/publish/`、`references/`、`private/`、`evidence/` 及所有本机游戏目录留在版本控制以外。
- 开发机的 `06-Game-Local.cmd`、`07-Platform-Board-Local.cmd` 依赖本机的增强副本和私有投影构建。普通玩家只取得玩家包。单机测试者使用单机包和自己的客户端。
- 平台控制台密钥、完整牌序、局内随机种子、私有回放、存档和个人配置不能进入玩家包、脚本参数示例或共享日志。原生投影公钥可以单独给本局测试者。
- 更换引擎前保留原程序及其私有回放。一个对战区从已验证的规则 ID 中选择，不同历史引擎构建使用独立程序、数据目录和端口。移动端接入可先完成协商、预设、对战动作与断线恢复，再接入对应版本的构筑数据和原生界面。
