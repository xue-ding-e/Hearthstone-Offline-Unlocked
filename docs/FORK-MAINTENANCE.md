# 同步 SoloStone 与维护公开版

## 分工与边界

本项目基于 [KeyStarr/SoloStone](https://github.com/KeyStarr/SoloStone)。当前分支的初始对照点为 `b1ced2a6`。上游负责单机规则、存档及原生显示。本分支额外提供可选的直接畅玩、桌面玩家及自建对战平台。跟随上游修复游戏规则时，优先保留原实现。联机消息和平台生命周期留在本分支。

| 位置 | 负责 | 升级时核对 |
|---|---|---|
| `engine/`、`facts/`、`data/` | 规则实现和可用资料 | 卡池变化、版本标识、构筑限制、旧版本回放 |
| `plugin/ProfileCatalog.cs`、`LocalProfile*.cs` | 档案、经济和授权投影 | 创建记录与现有进度兼容，原版档案和直接畅玩分开 |
| `plugin/NativeProfileSelector.cs`、`OfflineGuard.cs` | 原生设置、启动入口 | F7、首次启动、退出与恢复、AppContainer 边界 |
| `plugin/DeckCodeText.cs` | 独立的 v1 套牌代码读写 | 公开样本、客户端真实序列化、备选牌、多份同卡 |
| `shared/MatchLink/`、`NativeChallengeLobby.cs` | 受限游戏内接口 | F6、F9、过期数据、单次输入和失效的窗口 |
| `server/src/SoloStone.Server.Protocol` | 跨端消息和客户端状态 | 保持现有协议或明确升级。只向启用可选能力的设备发新消息 |
| `server/src/SoloStone.Server.Host`、`Core`、`Rules` | 准入、房规、结算、回放 | 不能信任客户端手牌和状态，不能在多个界面复制规则引擎 |
| `server/src/SoloStone.MatchLab`、`LocalPlay` | Windows 桌面交互和本机练习 | 窗口级测试、断线、配对、身份及牌序隐私 |
| `server/src/SoloStone.Platform` | 对战区管理及版本下载 | 管理鉴权、玩家端口隔离、下载白名单与回滚 |
| `installer/`、`.ci/` | 安装、程序更新、离线验收 | 来源、程序清单、摘要、依赖、发布用途和存档兼容 |

直接畅玩的永久获得记录和临时全卡显示分开。现有创建档案的 `profile-options.xml` 保留，运行中修改的开关以可选字段 `PlayOptions` 和牌表一起原子写入 `profile.xml`。已有的永久卡和配方不会因为关闭临时权限而撤销。预设按配方标记去重，修改过的套牌仍然保留。切换规则时先结束已有比赛及奖励流程。

## 合并流程

1. 保留内部工作仓库中的上游历史。在新的 `feature/` 或 `fix/` 分支提取一次上游更新，记录起点、目标提交和影响范围。不要把内部工作分支或本机配置直接推到公开仓库。
2. 先比较版本清单、存档架构、收藏与构筑接口、引擎和插件绑定，再处理冲突。保留上游的数据迁移逻辑和额外许可。避免整份覆盖启动器或档案实现。
3. 使用 `python3 tests/run.py --ci` 运行无本体测试，执行 `bash .ci/lan.sh accept`。真实绑定和投影检查在有匹配游戏的专属 Windows 验收机执行。涉及出牌消息时还需 R7 和真实拖牌验证。
4. 核对原版进度档、直接畅玩档、旧档、开局后禁止修改房规、既有购买记录和断线恢复。新版本不能覆盖旧版存档或私有回放。
5. 对外发布使用单独的公开历史。首发仅带经过审查的当前源码、开源声明和必要测试夹具。以后基于公开仓库现有主线创建分支和 PR，保留已发布历史；从内部同步时按已审查的变更增量提交。
6. 公开标签与运营版可以使用同一源码。默认地址、指向的资源、二进制摘要和运维授权不同。只有独立通过公开验收的版本允许标记为公开发行。所有源码检查、构建和测试均可在局域网完成。

## 重建程序运行包

运行包仅包含本项目的插件、引擎、启动器、已审查的加载器依赖与许可。程序文件保持与 SoloStone 兼容的文件名。组件升级须使用与本版对应的 SDK，选择符合 `installer/tested-client.json` 的本机参考程序集。游戏原始资料只留在持有人电脑上。

1. 内网无游戏节点运行 `bash .ci/lan.sh private-tools`，核对 `server/private/kit-tools/launcher` 的依赖集合。Windows 参考机通过 [BUILDING.md](BUILDING.md) 准备游戏引用，并执行以下命令。使用全新的 `$Artifacts` 路径。
2. 选择已核对过的运行输入包作为 `$Base`。对应提交号通过 Git 取得，`$Version` 为本次新的组件版本。工具只接受现有清单固定的起始输入。
3. 验证器会拒绝测试钩子、工具目录中的额外文件及加载器依赖变化。将输出清单交给维护者核对后更新 `.ci/offline-runtime.json`。用新版程序输入重新执行所有发布检查。

```powershell
$Project = (Get-Location).Path
dotnet build plugin/OfflineProbe.csproj -c Debug -p:EngineSource=true -p:Installer=true -p:NuGetAudit=false -p:DebugType=none -p:DebugSymbols=false -p:Deterministic=true "-p:PathMap=$Project=/_/" --artifacts-path $Artifacts
if ($LASTEXITCODE) { exit $LASTEXITCODE }
python installer/compose_runtime.py --baseline $Base --components "$Artifacts/bin/OfflineProbe/debug" --launcher $Launcher --version $Version --revision (git rev-parse HEAD) --output $NewRuntime
```

## 发布检查

禁止上传游戏安装目录、`.ssclient`、`.vault.zip`、`references/`、开发机日志、用户资料、账号和各类密钥。公开程序默认回环地址，不带任何运营环境。普通安装器没有私人测试入口。测试代码使用自建数据，外部贡献者无需游戏即可验证服务端。

程序对外发布前，复核许可证、提交作者邮箱、仓库主页、错误报告地址、用户可见文案、源代码可获得性和发布通道。保留 `NOTICE` 和许可证全文。历史测试夹具保持原样。不要为了通过测试重新生成黄金文件。
