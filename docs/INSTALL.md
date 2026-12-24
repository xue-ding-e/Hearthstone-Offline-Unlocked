# Installation

For **Hearthstone Offline Unlocked**, follow [the quick start](../README.md) or [the English player guide](README.en.md).
Choose `SoloStone-Play.exe` from [this fork’s releases](https://github.com/xue-ding-e/Hearthstone-Offline-Unlocked/releases).
The instructions below cover the upstream installer. Its releases do not include this fork’s LAN client or direct-play menu.

## Original SoloStone installer

> [!WARNING]
> **Alpha.** SoloStone is in early playtesting, so bugs and blockers can happen. Feedback is very welcome:
> if anything goes wrong, tell us on [Discord](https://discord.gg/e45QgKHmC2) or open an
> [issue](https://github.com/KeyStarr/SoloStone/issues).

SoloStone is an unofficial offline single-player mod for Hearthstone®. It requires your own legally obtained Hearthstone client. Not affiliated with, endorsed by, or sponsored by Blizzard Entertainment. Hearthstone is a trademark or registered trademark of Blizzard Entertainment, Inc.

## What SoloStone does to your PC

SoloStone makes a separate copy of the Hearthstone you already have, adds its own files to the copy, and keeps it
offline when launched through SoloStone. Choose Windows Firewall or AppContainer (Beta). SoloStone reads your original
Hearthstone folder without changing it. It never talks to a Blizzard service or logs in anywhere.

## Fair play and safety

- SoloStone runs a separate offline copy of the game. Always use the SoloStone shortcut. The launcher checks your selected protection before the game runs.
- It doesn't change your own Hearthstone, your Battle.net app or your account, and it never logs in.
- It has no online features, so it can't affect anyone else's games.
- SoloStone is an unofficial fan project, not affiliated with or endorsed by Blizzard Entertainment. Use it at your own risk; it comes with no warranty (see [LICENSE](../LICENSE)).

## Before you start

1. Windows 10 or 11, 64-bit.
2. Hearthstone installed through Battle.net.
3. About 12.5 GB free for the copy.
4. **Quit Battle.net and its update agent first.** Right-click the Battle.net icon in the tray and choose Quit.
   SoloStone refuses to install, update or run while they are open. Do the same every time before you play. If it
   still says Battle.net is running, give its updater a minute to finish. If SoloStone shows a process ID,
   check the matching PID and file location in Task Manager. Leave unrelated programs running.

## Download

From the [Releases page](https://github.com/KeyStarr/SoloStone/releases), download `SoloStone-Setup-<version>.exe`.

## Run the setup

1. Double-click `SoloStone-Setup-<version>.exe`.
2. **Windows will probably show a blue "Windows protected your PC" (SmartScreen) page.** The installer is not signed
   with a paid Windows code-signing certificate, so Windows does not know who made it. Choose **More info**, then
   **Run anyway**. This is expected. Do not turn off your antivirus or SmartScreen to get past it. To check the file
   first, see "Optional: check your download" at the end.
3. Setup installs the launcher for your account in `%LOCALAPPDATA%\SoloStone\app`. Only Windows Firewall needs administrator approval.
4. SoloStone's own setup window opens with five steps:

| Step | What you see | Does it write anything? |
|---|---|---|
| 1. How it works | A short explanation | No |
| 2. Your Hearthstone folder | Found for you, or choose it with Browse. It shows the client version SoloStone was last tested with and the version of yours | No |
| 3. Copy to | Default `%LOCALAPPDATA%\SoloStone\client`, with free space and path checks | No |
| 4. What will happen | Choose offline protection and whether to check for updates | No |
| 5. Do it | Progress for each step, and a Cancel button | Only here |

Closing the window or clicking Cancel in steps 1 to 4 leaves no copy of Hearthstone behind. SoloStone itself stays
installed, and its shortcut opens setup again until a copy exists.

5. Click **Install**. SoloStone copies the game first, then checks the protection you chose.

## Choose offline protection

In step 4 of the setup wizard, select one option. **Always launch the game through SoloStone.**

| Option | What to expect |
|---|---|
| **Windows Firewall** (default) | Windows asks for administrator approval during setup, after copying. It blocks outgoing connections for each copied program, even when opened directly. |
| **AppContainer (Beta)** | No administrator prompt. Windows starts the game in a restricted environment each time you press Play. **Opening Hearthstone.exe directly skips this protection.** |

If you decline the Windows prompt, choose **Ask again** or **Use AppContainer (Beta)**. Your copy is ready and you
do not have to copy the game again. A large number of programs can mean several prompts. Rules added before you
declined stay in place.

**Already installed?** Updating keeps your current choice. An upgrade from 0.6.0 starts in Firewall mode.
Close the game, then use **Use AppContainer (Beta)** or **Use Windows Firewall** in the launcher.
Both use the same game copy and saves. Switching to AppContainer leaves any existing firewall rules in place.
Switching back checks the rules and asks for permission if repairs are needed. Uninstalling may ask for permission
to remove rules left from an earlier choice.

Run SoloStone without administrator privileges for AppContainer. It needs local NTFS storage and running Windows
filtering services. SoloStone checks that Windows can start the game with no network permissions before saving the
choice. If a check fails, you can retry or choose the other option. SoloStone never falls back to an unprotected launch.

If setup stops, use **Try again** or **Open log**. When you reopen setup with an incomplete copy,
choose **Try again** for Windows Firewall or **Use AppContainer (Beta)** to finish without an
administrator prompt. To start over, choose **Remove partial copy**. The setup log is in
`%LOCALAPPDATA%\SoloStone\reports\installer.log`.

If a tracker changes or deletes the copy's `client.config`, the Windows launcher restores the verified file
at launch. It saves the last replaced copy in `%LOCALAPPDATA%\SoloStone\reports\client.config.replaced.txt`.
If the tracker keeps the file locked, close it and try again. A startup error shows the last step reached by
this launch. In Firewall mode, **Repair firewall** appears for broken or missing rules. You can also switch to AppContainer.

### If AppContainer won't start

- Close the game and open SoloStone under your usual Windows account, without **Run as administrator**.
  Wait for any update or copy operation to finish.
- Check that the game, saves and reports are on local NTFS drives. Windows must allow your account to
  change permissions on those folders. The **Base Filtering Engine** and **Windows Defender Firewall**
  services must be running, even if SoloStone has no firewall rules.
- If the launcher says **AppContainer cleanup is pending**, close the game and reopen SoloStone with the
  same Windows account and the original game and save folders. Let cleanup finish before moving files.
- If the check still fails, choose **Use Windows Firewall** in the launcher or setup wizard. Windows may
  ask for administrator approval. Keep the error message and [report the problem](../.github/CONTRIBUTING.md)
  if neither option works.

Trying a custom plugin? See [Custom plugins on Windows](MODDING.md) for the separate experimental copy.
Switching protection in the launcher does not create that copy.

## Your Hearthstone version

| Your client | What happens |
|---|---|
| The version SoloStone was tested with | Works |
| Same major and minor version, newer or older patch | Works, no warning |
| Same major version, different minor version | A **warning**. Tick "I understand" once to continue. Card text and rules can differ from the game |
| A different major version, or a version SoloStone cannot read, or a client on the known-problem list | **Blocked**. The window says why |
| The check finds that something SoloStone needs from your client is missing | **Blocked**, even for a patch-only difference |

If Hearthstone gets a new major version, you need a compatible SoloStone release to use that version.
Copies that are already installed keep working. The first time you accept a warning, your saves are backed up
first.

## What connects to GitHub

Only the launcher, and only if "Check for updates" is on:

1. It fetches a small release list, a signing-key file and their signatures from `raw.githubusercontent.com`.
2. Only if you choose **Update now** for a newer version, it downloads the update from `github.com` (GitHub hands the file over from
   `objects.githubusercontent.com` or `release-assets.githubusercontent.com`).

The launcher connects to nothing else. Every request is HTTPS to those four GitHub hosts, with no cookies, no login and no tracking,
and a redirect to any other host is refused. **GitHub sees what any web visitor shows: your internet address, and
that you fetched those files.** The signature is checked before the file is read, and an update that is not newer
than yours is ignored.

All update requests finish before the game starts. At every game start the mod tries two test connections on port 443,
one to 1.1.1.1 and one to a typical home-router address. If either gets through, the game quits. AppContainer also
requires an explicit denial from Windows for both attempts. If GitHub cannot be reached, you keep
your current version and can still play.

A few buttons in the game (help and bug reporting) open a web page in your normal browser. That happens only when
you click one.

**The off switch:** untick "Check for updates" in setup step 4 or in the launcher window, or run

```text
SoloStone.exe settings --updates off
```

With it off, the launcher makes no update requests. The game still runs its two startup connection tests.

## Playing and updating

The desktop and Start menu shortcut opens the launcher. It shows the client version SoloStone was tested with,
yours, the SoloStone version, update status, **Play**, **Roll back**, the update switch and **Uninstall**.

- If update checks are on, the launcher shows any available release before downloading the update.
  **Update now** installs it and restarts SoloStone after the swap.
  **Later** does nothing this time and asks again on the next start. **Skip this version** remembers that
  version and stops asking about it; a newer version is offered again. To install a skipped version anyway, run
  `SoloStone.exe update`, or wait for a newer version. You can play the current version in all
  three cases.
- On the first launch after an update, SoloStone checks that the mod loads. Some failures, including a startup
  timeout, can trigger automatic rollback. Closing the game early or failing an offline protection check can
  leave the update in place for another attempt. The launcher keeps the new version if the old one cannot
  safely read your saves.
- A release that would give a warning for your client asks first. A release for a different major version never
  installs by itself; the update is held and your current version keeps working.
- **Roll back** requires an intact previous copy and compatible saves. If the older version cannot read your
  saves, SoloStone offers **Restore backup** only when a compatible backup exists. Restoring moves the
  current saves aside and returns you to the progress in that backup.
- **Update client copy…** replaces your offline Hearthstone files. If a deck tracker edited the copy’s
  `client.config`, close the tracker, press **Play** once, then quit the game before you recopy.
  Otherwise, the damaged copy may be offered for rollback but fail verification when you try to restore it.
- Backups are in `%LOCALAPPDATA%\SoloStone\backups`. The newest three stay.

## SoloStone settings in Options

The game's **Options** has two extra buttons in its Other group: **SoloStone Options** and **Tracker Options**. Each
opens a window like the one **Sound Options** opens. **Back** or Escape returns to Options, and **Done** or a click
outside the window closes it.

**SoloStone Options** holds these. Turn Timer, NPC Deck Guess, Show Plain Cards, and Show Opponents' Pets take effect
from the next match. Language and UI Mode apply on the next start. The other settings change at once.

- **Turn Timer** puts the burning rope on your turns.
- **Legacy Handheld UI** makes mulligan cards and menu text larger on Desktop layout, for small screens.
- **FPS Counter** shows the frame rate in the top-right corner (top-left on Phone layout).
- **NPC Deck Guess (Experimental)** lets NPCs guess your deck from the cards you have played.
- **Show Plain Cards** shows golden, diamond and signature cards in their normal version in matches, yours and the
  NPC's, and a golden hero portrait in its normal version too. Your collection, decks and packs keep them as they are.
- **Show Opponents' Pets** (on by default): turn it off and NPC opponents bring no pet to the match. Your own pet and its XP
  are not affected.
- **Touch Controls** switches between mouse controls and Hearthstone's touch controls right away.
- **Pace: <tier>** opens the Pace page, and its **Back** returns to this window. The button is hidden during a match.
- **Language: <name>** is covered under "Game language" below.
- **UI Mode: <mode>** switches between **Desktop**, **Tablet**, and **Phone** layouts on the next start.
- **Restore Starter Decks** appears only while you have a starter deck hidden.

**Tracker Options** turns the match overlays on and off. All overlays start **off by default**; use **Enable All / Disable All** to flip them all at once, or toggle each one individually. One column has Countdown, Deck Tracker, Opponent Tracker,
Attack Counter, Secret Helper and Card History. The other has the deck tracker's Card Art, Deck Stats and Mulligan
Guide, then Hand Chips and Counter Chips. A change applies at once.

The settings are saved in `BepInEx\config\solostone.plugin.cfg` in the copy.

## Game language

The game starts in English, or in a language your copy has if it has no English files. With Simplified Chinese
(zhCN), the Change Profile and Report Issue buttons, save picker, save creation, Sandbox, Pace, NPC Difficulty
and issue report screens use Chinese. This also covers the SoloStone Options and Tracker Options panels and the
Help popup with the Discord invite. Other menus and the card text described under "Known issues" may remain in English.

To switch, open **Options**, then **SoloStone Options**, and press **Language: <name>**. It offers the next language
your copy has files for; with only one, pressing it explains how to add another. The change applies the next time you
start SoloStone, and until then the button shows the new name followed by "(restart)". The choice is saved as
`Language` under `[Display]` in `BepInEx\config\solostone.plugin.cfg` in the copy. `client.config` stays as shipped,
so the launcher's file check still passes.

### Adding a language

Your copy has the languages your Hearthstone had when you ran setup, usually just one. To add another:

1. In the Battle.net app, select Hearthstone, click the gear next to **Play** and choose **Game Settings**. Set the
   text language to the one you want and let Battle.net download it.
2. Quit Battle.net. In the launcher choose **Update client copy…**. If the build is unchanged, confirm the
   full recopy to bring in the language files. This replaces any previous rollback copy.
3. Start SoloStone, open **SoloStone Options** and press **Language: <name>**.

The new copy has the languages Battle.net left installed. If Battle.net removed your old language, SoloStone starts
in the new one. You can switch Battle.net back afterwards: the copy keeps the files it was made with.

## Match overlays

All match overlays are **off by default**. Turn them all on at once with **Enable All** (or toggle individual overlays) in **Options → Tracker Options**:

- **Deck Tracker** lists the cards still in your deck down the right edge of the screen, under the deck's name. It
  counts only cards you have seen leave or enter your deck, so a card shuffled in face down shows as "Unknown card".
  Each row shows the card's art, cropped like the game's own deck list, unless **Card Art** is off. The last line says
  how many cards are in your hand and in your deck, as in "4 cards in hand · 25 in deck". Its full size is its largest:
  drag the handle in its top-left corner to make it narrower (down to half the width) or shorter (down to three
  quarters of the height); the card list then scrolls with the mouse wheel or its scrollbar. The button in its
  top-right corner collapses it to the title bar and restores it. The size and the collapsed state are kept
  between matches (`DeckTrackerWidthPercent`, `DeckTrackerHeightPercent` and `DeckTrackerMinimized` under `[Display]`
  in `BepInEx\config\solostone.plugin.cfg`).
- **Opponent Tracker** lists the opponent's cards you have seen down the left edge: cards from their deck that they
  played, summoned or discarded, or that were revealed some other way, with how many copies. Cards they created during
  the match and played come in a separate "Created" list. The line under their name gives their class, and the last
  line how many cards are in their hand and in their deck. It shows only what the game showed you,
  so a Secret appears once it triggers and nothing in their hand is listed.
- **Attack Counter** shows how much damage each side's characters can still attack for this turn, or could on its
  next turn: left of your hero, under the opponent's portrait.
- **Countdown** shows the time left in your turn above the End Turn button. It runs only while the Turn Timer option
  is on.
- **Hand Chips** puts a chip under each card in the opponent's hand: a letter for how it got there and the round it
  came in. T3 is their draw at the start of round 3, D3 a card drawn by another card, C3 a card they created, R3 a
  card returned to their hand. K and M mark their opening hand, kept or got in the mulligan, and Coin is the Coin.
  The chip turns red when the card is Temporary. Hover a chip to read which card drew, created or returned it, if you
  saw that card.
- **Counter Chips** puts a chip on a hero power that was Imbued, with how many times, and beside a quest or sidequest
  with its progress.
- **Secret Helper** lists possible Secrets beside the opponent's hero. The list uses their class and the match format.
  Trapped Room uses Hunter, Mage, Paladin and Rogue Secrets. When a Secret goes off, the helper rules it out for the Secrets
  that were already in play beside it. It doesn't rule anything out when a Secret stays hidden. Hover a tile to see the
  full card.
- **Card History** applies to cards that resurrect minions that died, recast the spells you cast, or repeat the
  Battlecries you played. Hovering one shows the cards it would draw on so far, at 40% size, beside it. It reads
  the card's text, so an unusual wording may show nothing.

The chips, the attack counter and the countdown share one style: a dark pill with a gold edge.

Hover a card in either tracker to see the whole card beside the panel, at half the size of the game's enlarged card.

The T key hides and shows enabled overlays during a match. `DeckTrackerKey` under `[Display]` in `BepInEx\config\solostone.plugin.cfg` changes the key.

### Deck stats

Each finished match saves, in your profile, which of your cards you were offered and kept in the mulligan, your hand
after it, and which cards you drew and played, along with the opponent's class. Matches from before this version
count toward a deck's wins and losses but not toward its card win rates.

With **Deck Stats** on, the deck tracker shows the deck's record under its name, such as "12–7 · 63%   vs Mage 3–1"
for the class you're facing. Press S during a match to add three win rate columns to each card:

- **Mulligan**: games where the card was in your hand after the mulligan.
- **Drawn**: games where you drew it at any point, your opening hand included.
- **Played**: games where you played it.

A game counts once per card, however many copies you drew or played. Rates are green above 50% and red below. A dash
means no games yet. `DeckStatsKey` under `[Display]` changes the S key.

With **Mulligan Guide** on, each card offered in the mulligan gets a box under it: how many times you kept it out of the
times it was offered, and your win rate with it in your opening hand.

### Stats screen

The **Stats** button sits above **Help** in the bottom-right corner of the main screen. It lists decks you still own with at least one Ranked or Casual
win or loss, most played first. Pick one to see:

- its record, split into Ranked and Casual;
- its record against each opponent class;
- each card's Mulligan, Drawn and Played win rates, which match the tracker's S columns, plus how often you kept it
  when it was offered and how many games you played it in;
- its last 10 wins or losses (ties are excluded), with the opponent, the length in turns, the mode and the date.

The screen reads the same match history as the tracker, so it shows data even with **Deck Stats** turned off. Press
Close or Escape to leave.

## Files and permissions on Windows

- SoloStone reads your original Hearthstone folder. It leaves Battle.net, your Blizzard account and your
  original game settings alone.
- Your saves live in `%LOCALAPPDATA%\SoloStone\saves`. Switching protection uses the same saves.
  Windows also lists the launcher in Installed apps.
- In Firewall mode the copy stores preferences in `HKCU\Software\SoloStone Offline Mods\Hearthstone`
  and options in `%LOCALAPPDATA%\Blizzard\Hearthstone\SoloStone`. It may also write to
  `%USERPROFILE%\AppData\LocalLow\SoloStone Offline Mods\Hearthstone`.
- **Windows Firewall** adds rules named `SoloStone-<install id>-...` for the copied programs. Windows may
  ask for permission to run `cmd.exe` and `netsh.exe` when SoloStone adds, repairs or removes those rules.
- **AppContainer (Beta)** uses a Windows profile for the restricted game. In a regular installation,
  the launcher temporarily gives that profile read access to the game copy and installation record.
  It also grants write access to saves, reports, logs, the mod loader's cache and configuration folders,
  and the preferences key `HKCU\Software\AppDataLow\Software\SoloStone Offline Mods\Hearthstone`.
- SoloStone removes those permissions and the profile after the check or game session. If the launcher
  closes unexpectedly, it retries cleanup under the original Windows account. See
  [AppContainer troubleshooting](#if-appcontainer-wont-start).

## Uninstall

Use **Uninstall…** in the launcher or remove SoloStone from Windows Settings. SoloStone checks ownership,
removes any rules it created, and removes the offline copy and launcher. **Move anything you added to
the copy folder elsewhere first.** Uninstall deletes the entire copy folder.

Windows Settings keeps your saves. The launcher can also delete your saves and save backups if you select
**Also delete my saves** and confirm. Otherwise, both `saves\` and `backups\` remain in
`%LOCALAPPDATA%\SoloStone`. Logs and launch markers remain in `reports\` and can include your Windows
user name. To remove just the logs, delete the log files inside `reports\`. Deleting the entire SoloStone
folder would also delete any saves and backups still there.

## "Windows Firewall is switched off for the network adapter"

This message applies to **Windows Firewall mode**. A VPN or virtual network program may have excluded
an adapter from a firewall profile. SoloStone checks all profiles, including inactive ones, because
Windows can switch networks while you play.

If the launcher offers **Use AppContainer (Beta)**, you can try it without changing your adapter settings.
See [Choose offline protection](#choose-offline-protection).

To stay in Firewall mode, check the adapter and profile named in the message. In **Windows Defender Firewall
with Advanced Security**, open **Windows Defender Firewall Properties**. On the named profile tab, select
**Customize** next to **Protected network connections**. Include the affected adapter if you know it should
be protected. Changing this setting can affect other applications. If Windows no longer lists the adapter
or your organization manages the computer, ask the administrator for help.

## Known issues

- **Card text follows SoloStone's own file.** For the cards in the fixed set and the cards they create, SoloStone
  shows the English text from its own card file on any client and in any client language. After Hearthstone balance
  patches, that text can differ from your client's or the live game's. Cards SoloStone does not play show your
  client's own text.
- **Hearthstone updates:** a new major version can block setup or a recopy. Your existing offline copy
  can still run. See [Your Hearthstone version](#your-hearthstone-version).
- **Quit Battle.net first.** Do not run your normal Hearthstone at the same time as SoloStone. Running both together
  has not been tested.
- **Third-party firewalls:** SoloStone checks Windows Firewall in Firewall mode. It cannot verify rules
  in another firewall product.
- **Antivirus:** a loader file in the copy (`winhttp.dll`) can trigger false alarms in some antivirus programs.
  Do not switch your antivirus off. If it flags the file, check the installer as in "Optional: check your download" and
  report it to your antivirus vendor as a false positive. If you are not comfortable, do not install.
- Steam Deck is not supported yet. For Linux, see [LINUX.md](LINUX.md). See "Game language" for language support.

Problems or questions: see [CONTRIBUTING.md](../.github/CONTRIBUTING.md). Logs in `%LOCALAPPDATA%\SoloStone\reports` can include
your Windows user name and folder paths; remove those before you post a log.

## Optional: check your download

For people who want proof the file is genuine. Most players can skip this.

Also download `SHA256SUMS` and `SHA256SUMS.minisig` from the same release.

In PowerShell, in the folder you downloaded to:

```powershell
Get-FileHash .\SoloStone-Setup-<version>.exe -Algorithm SHA256
```

The hash printed must match the line for that file in `SHA256SUMS` (upper or lower case does not matter). A matching hash only proves anything if
`SHA256SUMS` itself is genuine, so also check its signature with [minisign](https://jedisct1.github.io/minisign/):

```text
minisign -Vm SHA256SUMS -P RWSsM35KycCUtK/VB0YlewJOA99zkss4+lMLTL7yVzm56kxILzP7W4PN
```

It must say the signature is valid. If the hash or the signature does not match, do not run the file, and tell us
(see [SECURITY.md](../.github/SECURITY.md)).
