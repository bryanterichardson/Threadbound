# Threadbound - Silksong Multiplayer Mod

Play Hollow Knight: Silksong with 2–4 players on Steam.

[**Download Threadbound 0.3.12 for Windows**](https://github.com/bryanterichardson/Threadbound/releases/download/v0.3.12/Threadbound-0.3.12-Bundled.zip) · Requires Steam Silksong **1.1.33502**.

Everyone in the party needs the same Threadbound version. Threadbound runs bundled copies of BepInEx, SSMP and Enemy Sync Revamped. The launcher installs and repairs them locally without downloading dependencies.

## How to play

1. Open Steam and close Silksong. Each player extracts the ZIP outside the game folder.
2. Run **Threadbound.Launch.exe**. Look for **THREADBOUND / CO-OP SAVES** before selecting **Start Multiplayer**.
3. One player chooses **Host a party** and shares the six-character code. Steam friends of the host choose **Join by code**.
4. Guests choose **Ready up**. The host selects **Start together**. Use fresh co-op slots for a new campaign or your existing slots to continue.

Click a color in your row to choose a preset. Each player gets a different color. **Design cloak** is optional. Press **F3** in game to cycle through styles, including your saved design, and back to your preset.

Launch Silksong from Steam for solo play. Your co-op saves stay separate.

## Features

- Explore separately and find friends on the map by color and number.
- Share checkpoints, rosaries, keys and story progress.
- Spend one shared key to open a door for everyone. Covers 12 doors, including the Wormways entrance.
- Buy craftmetal and Memory Lockets once. Each friend gets a copy, even if they join later.
- Break a friend’s cocoon to revive them while exploring.

Stuck in a conversation or outside a boss gate? The host can press **F6**, **F10**, then **F11** within five seconds to wipe the party and retry at the last checkpoint. Shared rosaries are at risk.

## Co-op saves and backups

Paste this path into the File Explorer address bar to find your co-op saves.

`%LOCALAPPDATA%\Threadbound\Silksong\BepInEx\ThreadboundSaves`

To **back up all slots**, close the game and launcher, then copy the entire `ThreadboundSaves` folder somewhere safe. Each player should do this on their own PC.

To **restore an automatic backup**, back up your current saves first. Open `%LOCALAPPDATA%\Threadbound\Silksong\Backups` and choose your account, slot and backup date. Copy both files from that folder (for example, `user1.dat` and `user1.threadbound`) into your account folder under `ThreadboundSaves`.

If you use `--portable`, both paths start in `ThreadboundData` beside the launcher instead of `%LOCALAPPDATA%\Threadbound\Silksong`.

Thanks to Extremelyd1 and the [SSMP](https://github.com/Extremelyd1/SSMP) team, LeanZo and Brothergaming52 for [Enemy Sync Revamped](https://github.com/LeanZo/enemy-sync-revamped), and the [BepInExPack Silksong](https://github.com/silksong-modding/BepInExPack-Silksong) team.
