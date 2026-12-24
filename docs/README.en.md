# Hearthstone Offline Unlocked

A community fork of [SoloStone](https://github.com/KeyStarr/SoloStone) for offline play, a full supported collection and private LAN matches. The [Chinese quick start](../README.md) and [operator guide](SERVER-OPERATIONS.md) cover the current preview.

**[Download the Windows launcher](https://github.com/xue-ding-e/Hearthstone-Offline-Unlocked/releases/download/platform-v0.9.0-preview.7/SoloStone-Play.exe)** · [Release assets and checksums](https://github.com/xue-ding-e/Hearthstone-Offline-Unlocked/releases)

The Windows launch menu is currently in Chinese. The game can use its installed language. Choose the entry that fits your setup.

| Launcher entry | What it does |
|---|---|
| 直接开玩 · 全解锁 | Open an independent profile with the supported collection, available cosmetics, deck templates, golden preference and unlimited currencies. No profile-selection step on a normal launch |
| 原版进度模式 | Keep SoloStone's collection, progression and separate save slots |
| 桌面离线练习 | Start a desktop match against a local opponent without a game installation |
| 进入大厅 / 创建房间 | Join or host a room on a trusted private platform |
| 游戏内联机 · 好友约战 | Launch the isolated game and an opt-in network companion together |

For the native game interface use your own compatible Windows installation, tested against 37.2.0 Build 258741. Close the game and Battle.net before preparing the copy. Use a non-elevated Windows account on NTFS. The independent copy needs about 15 GiB free. The original installation and the progression profile are kept separate. Use F7 at Home to edit local play settings. Inventory changes reload the active profile.

The desktop player can import full annotated deck lists or raw v1 deckstrings. Cards still need to exist in the selected format and pass room policy. The order of the cards in an editor and cosmetic selections are not part of a deckstring.

For LAN play, use the same ruleset on both devices. Launch the platform package, then share its game endpoint (default TCP port 17890) with players. The public build defaults to loopback. Use the friends tab to opt into presence, exchange device player numbers and challenge a specific opponent. F6 opens invitations at Home, F9 is the in-game action panel and F8 toggles masked deck receipts. The experimental F10 native board requires a separately built projection server and your own references.

The default build uses loopback or a trusted LAN. An operator can [invite two specific players and run a separate HTTPS/WSS gateway](INVITED-MATCHES.md) for external testers. Both players must confirm. Keep the management key and console private. Do not expose the unencrypted match port to the internet. Offline games do not require a Battle.net sign-in. The optional GitHub update notice is off by default. It never runs downloaded code.

This unofficial non-commercial project does not include the Hearthstone client or assets and cannot change official accounts. See [licences](../NOTICE), [build notes](BUILDING.md), [maintenance](FORK-MAINTENANCE.md) and [protocol](PLAYER-PROTOCOL.md).
