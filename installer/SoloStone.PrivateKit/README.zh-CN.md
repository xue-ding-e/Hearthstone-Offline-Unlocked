# SoloStone 私人离线测试包

这份包供持有人在自己的设备上复用归档的 Windows 客户端，包含启动器、单机组件、独立对战程序和一份原始版本快照。无需预装战网、登录账号或在每次测试时联网下载游戏。请把整包保存在私有磁盘，不要上传到 Git、玩家下载页、公开 Release 或通用流水线产物。

## 第一次使用

1. 把整个交付目录放在本机较短的 NTFS 路径。只需复制五个文件，即 `SoloStone-Private.exe`、对应的 `.exe.config`、一份 `.vault.zip`、同名 `.sha256` 和本说明。不要复制另一台机器上的 `ready-*`。原始版本 37.2 约 12.5 GiB，保留压缩包后再留 28 GiB 可用空间，整套预留 41 GiB。请勿放在网盘同步目录、网络共享、FAT32 分区、原始游戏目录或仓库内。
2. 使用 Windows 10/11 x64、.NET Framework 4.8 或以上和可运行游戏的图形桌面。退出炉石和战网，保持 Windows 防火墙及基础筛选服务运行。使用普通用户权限双击 **SoloStone-Private.exe**。请勿选择“以管理员身份运行”。
3. 首次会检查整包、展开到同级 `ready-摘要前缀`、核对版本并从干净副本安装。默认进入「直接开玩 · 全解锁」，无需手动建档。原版进度模式从 `04-Progress.cmd` 打开。今后直接运行相同入口即可。每份游戏在自己的 AppContainer 中运行，请始终经引导程序启动。
4. 主界面按 F7 调整全卡、外观、金币、粉尘和金色偏好。`06-Linked.cmd` 会启用桌面联机助手，按 F6 约战，F9 查看对局。独立对战、练习、自由组牌可使用已展开目录内的 `SoloStone-Play.exe`，联网房间需要能连接运营方的对战服务。原始游戏的单机入口与独立对战程序各有自己的界面。

也可以使用支持 ZIP64 的工具解压一份完整的 `.vault.zip` 到新建的空目录，校验摘要后双击解压目录内的 `00-Start.cmd`。无需用资源管理器浏览压缩包内部运行程序。不要移动已经完成安装的工作目录，安装记录与绝对路径绑定。

## 私有 CI

在专用副本的根目录执行。使用外层入口可以自动展开。使用已展开目录的入口可以跳过打开原始压缩包。命令均返回进程退出码，0 表示完成，非零时应中止本次测试并记录错误。

```powershell
.\SoloStone-Private.exe --verify
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
.\SoloStone-Private.exe --prepare
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
.\SoloStone-Private.exe --smoke
exit $LASTEXITCODE
```

| 参数 | 含义 |
|---|---|
| `--extract` | 仅展开，已有对应目录则复用，不启动客户端 |
| `--verify` | 校验程序、清单、原始文件和多余文件。外层入口还会重新核对压缩包摘要 |
| `--check-client` | 在 Windows 上让真实启动器核对游戏版本、构建号和可用性 |
| `--prepare` | 在 Windows 上安装或复用独立运行副本，不进入游戏 |
| `--refresh` | 仅限已验收的程序升级。在同一个独立副本中核对版本，先备份再刷新自研组件。要求原始客户端、加载器和安装记录匹配 |
| `--smoke` | 自动准备并启动游戏，确认本次进程、响应窗口、插件标记、客户端检查及存档选择页，然后正常关闭并检查退出结果 |
| `--run` 或双击 | 使用全解锁模式，自动保留偏好和套牌 |
| `--progress` | 进入 SoloStone 进度模式，与直接开玩分开保存 |
| `--linked` | 启动桌面联机助手与游戏，显式开启后再连接可信局域网 |
| `--smoke-unlocked` | 在空白副本自动进入畅玩模式，检查全解锁、跳过选档及主页稳定，再正常退出。成功时本次新建的数据保留在 `work/SoloStoneMods/smoke-history`，可重复验收 |

首次投入使用或归档传输后执行 `--verify`，常规作业只需 `--smoke`。单机同一时间仅运行一个测试。真正的界面测试要求已登录的 Windows 交互桌面及可用的显卡驱动。无头 Linux 可在已安装兼容 Mono 的机器上执行 `mono SoloStone-Private.exe --verify`，也可在源码目录使用 Python 校验整个 ZIP64。Linux 文件验证不计作 Windows 游戏运行成功。

`--smoke` 的成功标志为 `PRIVATE_E2E_OK stage=save-picker responsive=true fresh=true closed=true`。这个检查只到存档选择页，到达后即退出，不会创建存档、替玩家选牌或完成对局。对局验收另跑平台测试。不要使用真实个人存档做自动化测试。需要手动游玩时给手动作业和自动化作业各自保留一份独立的展开目录。

新版可在已经展开的 `ready-*` 目录中创建独立程序版本。用 `installer/private_kit.py assemble` 额外指定 `--reuse READY --out READY/editions/版本名`，可以只复用原始的 `game` 文件夹。新版本使用全新的 `work`，不会读取其他版本的存档。该目录单独复制到其他机器无法使用，跨机器请复制完整离线包。

## 文件与恢复

- `game/` 放原始版本，`app/` 放该版本的启动组件，两处都应保持原样。
- `work/SoloStoneMods/client/` 是可运行副本，`work/SoloStoneMods/saves/` 是本副本专用存档，`work/SoloStoneMods/reports/` 是本机诊断信息。不要上传日志、存档和完整工作目录。
- 首次建立副本中断时再次执行 `--prepare`。检测到校验失败或已有不匹配的工作目录时，先保留旧目录和存档，再把交付的五个文件复制到另一空目录重新展开。程序不会自动删除已用过的存档。
- 同目录的 SHA-256 文件用于发现传输和磁盘损坏。请从可信的私有来源取得文件，并按独立记录核对摘要。每个版本使用各自的目录，禁止混用。
