# Custom plugins on Windows

The experimental `--modded` option creates a **second full game copy** for trusted BepInEx plugins.
You only need it to try custom plugins. For ordinary play, choose [offline protection in the launcher](INSTALL.md#choose-offline-protection).

## Before you start

- Requires SoloStone 0.7.0 or newer.
- Allow space for another Hearthstone installation on the drive containing `%LOCALAPPDATA%`.
  The location is fixed at `%LOCALAPPDATA%\SoloStoneMods`.
- This copy has its own `saves` folder. It does not import your normal progress or update automatically.
  Use a separate launcher folder so a normal SoloStone update cannot replace the files this copy needs.
- The modded copy uses AppContainer. Use a standard Windows session, local NTFS storage and running
  Windows filtering services. Always start through SoloStone. Opening the copied game directly skips
  AppContainer protection.
- Plugins run code and can damage this copy's saves. Only install plugins you trust. Back up the saves
  before trying one. SoloStone still verifies its core files.

## Set up and play

1. Quit Hearthstone, Battle.net and SoloStone. Create `%LOCALAPPDATA%\SoloStoneModsLauncher`.
   Copy the contents of `%LOCALAPPDATA%\SoloStone\app` into it, including the DLLs and `payload`
   folder. Leave out `unins*` files and `.solostone-app`. Open PowerShell in `SoloStoneModsLauncher`.
   Use this folder for every command below, including recovery and removal.
2. Run setup once. Substitute your original Hearthstone folder and wait for setup to finish.

   ```powershell
   .\SoloStone.exe setup --modded --source "C:\Program Files (x86)\Hearthstone"
   ```

3. Put your plugin files in `%LOCALAPPDATA%\SoloStoneMods\client\BepInEx\plugins\Custom`.
4. Start this copy from PowerShell each time you want to play with plugins.

   ```powershell
   .\SoloStone.exe launch --modded
   ```

If SoloStone shows a [client version warning](INSTALL.md#your-hearthstone-version), read it first.
If you accept the risk, add `--accept-warning` to the end of the setup command and to each launch
command for that version. This option cannot override a blocked client.

Your regular shortcut still opens your normal SoloStone installation.

## Recover, remove or update the modded copy

If setup was interrupted, run `.\SoloStone.exe recover --modded`. If the launcher asks you to rename
the folder, first back up `saves` and `Custom` if present. Run setup again, then copy your saves back
before playing. Keep the old folder until you have checked your progress.

If Hearthstone updated during setup and recovery says it cannot rebuild the preview, run
`.\SoloStone.exe uninstall --modded` to clear the partial setup, then repeat setup with the current
Hearthstone folder. This keeps your saves.

To remove the modded copy, close the game and move your plugins out of `Custom` first. Run
`.\SoloStone.exe uninstall --modded`. This removes the game copy and keeps its saves and reports.

To update, back up your modded saves and remove the modded copy as above. Repeat setup with the new
launcher files in a fresh folder. Check plugin compatibility before putting plugins back. You can delete
the old `SoloStoneModsLauncher` folder once you no longer need that version.
