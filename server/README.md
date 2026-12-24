# 炉石传说离线畅玩版 · 自建联机平台

玩家可在同一对战区用固定设备编号定向约战。选择进入大厅或创建房间后，在「好友约战」上线并收藏对方。游戏内联机助手会把当前可用的操作和已脱敏牌序提供给隔离游戏进程。好友编号、牌表导入和约战消息按[客户端协议](../docs/PLAYER-PROTOCOL.md)校验。

实验分支使用同一源码仓库。中央平台、玩家程序、单机插件分别构建和启动。玩家可以自组牌，房主可以追加房规，运营人员负责管理对战区、查看私有对局和核验回放。

测试人员先看[全解锁、单机、联机与自由组牌](../docs/TESTER-START.md)。运营人员参考[部署与运维手册](../docs/SERVER-OPERATIONS.md)和[双端测试手册](../docs/MATCH-LAB.md)。Windows 玩家优先从内网玩家页下载 `SoloStone-Play.exe`，也可用小型启动器 `SoloStone-Start.exe` 自动获取匹配版本的程序。[实现边界](../docs/REMOTE-BACKEND-STATUS.md)列出了已验证范围和后续工作。

发行包按角色拆分，部署中央平台只需下载对应系统的 `SoloStone-Platform-*`。纯联机用户可单独下载 `SoloStone-Player-Setup.exe`。完整包额外提供无本体离线练习和个人增强副本管理。需要本机增强版的玩家另用 `SoloStone-Sandbox-Setup.exe` 和自己的客户端。开发者可查阅[自动发版和运行时依赖](../docs/PLATFORM-DEVELOPMENT.md#更新单机程序依赖)及[离线版本管理](../docs/OFFLINE-VERSIONS.md)。

## 从源码运行

在仓库根目录使用 `global.json` 指定的 SDK。在一个终端启动中央平台。

```powershell
dotnet run -c Release --project server/src/SoloStone.Platform -- --open
```

在另一个终端启动两个独立连接到同一平台的窗口。玩家程序当前使用 Windows Forms。

```powershell
dotnet run -c Release --project server/src/SoloStone.MatchLab -- --pair
```

在 Windows 上创建自带运行时的发布目录。默认输出到 `server/publish/windows-x64`。重新发布请指定空目录。

```powershell
./server/Build-Lab.ps1
./server/Build-Lab.ps1 -Runtime linux-x64 -OutDir ./server/publish/linux-x64
```

## 打包和验证

在 PowerShell 7.4 或更高版本中，将上面构建的干净目录按角色打包。参数可单独使用。不要把已运行的对战区数据目录作为输入。自动打包见[内网构建手册](../docs/LAN-CI.md)，仓库和版本管理见[开发指南](../docs/PLATFORM-DEVELOPMENT.md)。

```powershell
./server/Pack-Lab.ps1 -WindowsBuild ./server/publish/windows-x64 -LinuxBuild ./server/publish/linux-x64 -OutDir ./server/publish/packages
```

在另一空目录中打包单机测试启动器，可加上 `-SandboxApp` 指向 `installer/build.ps1` 通过验证的 `app` 目录。脚本核对插件清单并生成 `SHA256SUMS.txt`。原生棋盘投影运行目录和安装好的游戏副本均不能打包。

## 代码布局

| 目录 | 职责 |
|---|---|
| `src/SoloStone.Platform` | 多对战区生命周期、配置持久化、运营管理网页和仅回环可访问的管理 API |
| `src/SoloStone.Server.Host` | TCP 监听、版本协商、公开大厅、邀请、双座位、掉线恢复、超时结算、离线核验命令 |
| `src/SoloStone.Server.Protocol` | 玩家协议 v3、有限长度 UTF-8 JSON Lines、单读循环、消息和牌序检查 |
| `src/SoloStone.Server.Core` | 版本、幂等、私有日志、分座位快照、运营视图和回放重算 |
| `src/SoloStone.Server.Rules` | 原引擎适配、卡池准入、构筑校验、套牌代码、受限的公共事件 |
| [`native/SoloStone.NativePlatform`](native/README.md) | 可选的本机原生棋盘投影进程，须提供本机引用，不进入通用发布包 |
| `src/SoloStone.MatchLab` | Windows 玩家窗口、组牌管理、公开摘要存档和本机游戏关联 |
| `../shared/DeckProof` | 牌堆观察、四组承诺和玩家遮掩逻辑 |
| `../shared/MatchLink` | 客户端与本机游戏插件之间的单座位显示和操作格式 |
| [`samples/SoloStone.Player`](samples/SoloStone.Player) | 不依赖引擎和窗口的玩家示例，见[玩家协议与跨端接入](../docs/PLAYER-PROTOCOL.md) |
| `tests/` | 协议、对局、平台、规则、双端 TCP 和 Windows 窗口测试 |

平台在可信局域网使用，默认只监听回环。玩家程序不依赖运营端程序集。任何官方游戏文件、凭据、牌序日志和存档均不属于发布包。
