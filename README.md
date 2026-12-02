<div align="center">

<img src="Assets/app-icon.png" width="112" alt="Kokiri Save Manager icon" />

# Kokiri Save Manager

**Back up and move your *Ocarina of Time* Remake (Switch 2) saves between emulators and recompiles – safely.**

![Platforms](https://img.shields.io/badge/platforms-Windows%20%7C%20Linux%20%7C%20macOS-2f7d32)
![.NET](https://img.shields.io/badge/.NET-10-512bd4)
![License](https://img.shields.io/badge/license-MIT-blue)

</div>

---

Playing the same adventure in more than one place? Kokiri Save Manager keeps track of every installation – emulators
and recompiles alike – shows what is in each save slot at a glance, and copies slots between them without ever risking
your progress: every change is backed up first, verified with checksums and rolled back if anything goes wrong.

## Features

### See every save at a glance
- **Instances** – one entry per installation, tagged as `Emulator`, `Recompile` or a custom tag of your own. Add the
  program's path and its icon becomes the picture of the instance, with a **Play** button to start it.
- **Slot cards** – the in-game screenshot, location, hearts, rupees, Gold Skulltulas, spiritual stones and medallions,
  child or adult Link, save time and the autosave flag. The slot the game continues with is marked as *Newest*.
- **Filter and sort** – show only autosaves or manual saves, child or adult; sort by slot or by save time.
- **Compact view** – smaller cards without the big screenshot, if you have many slots.

### Backups you can trust
- **Back up** whole instances, the selected slots or a single slot (right-click it). Each backup is a plain folder with
  a `backup.json` that lists every file with its SHA-256 checksum.
- **Automatic backups** of new instances and before a slot is cleared; transfers and restores back up the target
  first, too (on by default).
- **Backup check** – compares every backed-up file with its checksum, on demand or at every start. A damaged backup is
  marked on its instance.
- **Load from backup** – bring back a whole backup or single slots, from any instance.
- **Export** a backup as a ZIP file to your desktop (it is also copied to the clipboard, ready to paste).

### Move slots between installations
- **Transfer** slots from one instance to another, side by side with a preview of what is overwritten, created or
  removed – including a warning when the target slot is newer.
- **Safe by design** – files are staged and verified before anything is replaced, the target can be backed up first,
  and everything is rolled back on an error. Transfers wait while the target's program is running.

### And more
- **Slot context menu** – view the screenshot, back up the slot, open its folder or clear it (two confirmations, always
  with a backup first).
- **Log** – every action and error, live in the **LOG** console and in daily log files with full details for bug reports.
- **Update check** – the version badge turns gold when a new release is out; the *About* window shows the changelog.
- **Forest theme** – a day and a night look that follows your system, or one of your choice.

## Installation

Download the file for your system from the [**Releases**](../../releases) page – no installation and no .NET runtime
needed.

| System | File | Notes |
| --- | --- | --- |
| Windows 10 / 11 | `KokiriSaveManager-win-x64.zip` | Unpack and start `KokiriSaveManager.exe`. |
| Linux | `KokiriSaveManager-linux-x64.tar.gz` | Unpack, then `chmod +x KokiriSaveManager` once. |
| macOS | `KokiriSaveManager-osx-arm64.zip` / `-osx-x64.zip` | The app is not signed: the first time, right-click it and choose **Open**. |

## Getting started

1. Click **Add instance** and pick the folder with the saves (see below). Give it a name and, optionally, the program.
2. Repeat this for every emulator or recompile you play on.
3. Back up, compare and move slots – each card's buttons and a right-click on a slot show what is possible.

## Where are the saves?

The **Saves Path** must point directly at the folder that contains:

```
account.sav
option.sav
slot_00/caption.sav
slot_00/progress.sav
slot_01/…
```

### Emulators

Emulators keep the saves in their own profile. For lichii, for example, that is `%APPDATA%\lichii` on Windows, and the
lichii directories under `$XDG_DATA_HOME`, `$XDG_CONFIG_HOME` and `$XDG_CACHE_HOME` on Linux and macOS. Without XDG
overrides, these are `~/.local/share/lichii`, `~/.config/lichii` and `~/.cache/lichii`. An existing portable `user/`
directory still takes priority and is not imported or changed by the wizard.

### Recompiles

Recompiles usually keep their saves next to the program, e.g. in a `user/save/…` folder inside the installation
directory.

> **Tip:** paths may contain `~`, `%APPDATA%` (Windows) or `$HOME` / `${XDG_DATA_HOME}` (Linux, macOS).

## How your saves are protected

- **There is always a way back.** Clearing a slot always backs it up first; transfers and restores back up the
  target first unless you switch that off.
- **Every copy is verified** with SHA-256 – a backup is only kept when all of its files match.
- **All or nothing.** A transfer writes its files next to the originals first and only then swaps them; if any step
  fails, the original files are put back.
- **Running games are respected.** While the target's program is running, transfers and restores are blocked (this
  can be switched to a warning in the settings).
- **Only the slots you choose** are touched – everything else in the save folder stays as it is.

## Where Kokiri Save Manager keeps its own files

| | Settings | Backups and logs |
| --- | --- | --- |
| Windows | `%APPDATA%\KokiriSaveManager` | `%APPDATA%\KokiriSaveManager` |
| Linux | `~/.config/KokiriSaveManager` | `~/.local/share/KokiriSaveManager` |
| macOS | `~/Library/Application Support/KokiriSaveManager` | `~/Library/Application Support/KokiriSaveManager` |

The backup folder can be moved in the settings (existing backups can be copied over). Log files are named
`ksm-YYYY-MM-DD.log` and kept for 14 days by default.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
git clone https://github.com/xVotexX/Kokiri-Save-Manager.git
cd "Kokiri Save Manager"
dotnet run --project "Kokiri Save Manager.csproj"
```

A self-contained build for one system:

```sh
dotnet publish "Kokiri Save Manager.csproj" -c Release -r win-x64     --self-contained -p:PublishSingleFile=true
dotnet publish "Kokiri Save Manager.csproj" -c Release -r linux-x64   --self-contained -p:PublishSingleFile=true
dotnet publish "Kokiri Save Manager.csproj" -c Release -r osx-arm64   --self-contained -p:PublishSingleFile=true
```

Built with [Avalonia UI](https://avaloniaui.net) and the [.NET Community Toolkit](https://github.com/CommunityToolkit/dotnet).

## FAQ

**Does it work with the original Nintendo 64 game?**
No – only with the saves of the *Ocarina of Time* Remake for Nintendo Switch 2.

**Something went wrong – what should I send?**
Open the **LOG** console (bottom right) and click *Log folder*. Today's log file contains every step with all details.

**Can I use my backups without the manager?**
Yes. Every backup is a normal folder with the original save files – copy them back by hand if you ever need to.

## Credits

- [Avalonia UI](https://avaloniaui.net) (MIT license)
- [.NET Community Toolkit](https://github.com/CommunityToolkit/dotnet) (MIT license)
- Save format research: OOT-SW2SE by Traiver (MIT license)

Developed with AI: much of the code was written with Claude Code by Anthropic.

## Disclaimer

Kokiri Save Manager is a fan-made tool and is not affiliated with or endorsed by Nintendo. *The Legend of Zelda* and
*Ocarina of Time* are trademarks of Nintendo. No game files or Nintendo assets are included – you need your own saves.
Always keep a copy of saves that matter to you.

## License

[MIT](LICENSE) © 2026 xVotexX
