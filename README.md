<div align="center">

<img src="Assets/app-icon.png" width="112" alt="Kokiri Save Manager icon" />

# Kokiri Save Manager
Playing the same adventure in more than one place? Kokiri Save Manager keeps track of every installation – emulators
and recompiles alike – shows what is in each save slot at a glance, and copies slots between them without ever risking
your progress: every change is backed up first, verified with checksums and rolled back if anything goes wrong.

<a href="#installation"><img src="https://img.shields.io/badge/Windows-0078D4?style=for-the-badge&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCc%2BPHBhdGggZmlsbD0nd2hpdGUnIGQ9J00zIDNoOC41djguNUgzek0xMi41IDNIMjF2OC41aC04LjV6TTMgMTIuNWg4LjVWMjFIM3pNMTIuNSAxMi41SDIxVjIxaC04LjV6Jy8%2BPC9zdmc%2B" alt="Windows"></a>
<a href="#installation"><img src="https://img.shields.io/badge/Linux-FCC624?style=for-the-badge&logo=linux&logoColor=black" alt="Linux"></a>
<a href="#installation"><img src="https://img.shields.io/badge/macOS-000000?style=for-the-badge&logo=apple&logoColor=white" alt="macOS"></a>
<br>
<a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10"></a>
<a href="https://avaloniaui.net"><img src="https://img.shields.io/badge/Avalonia-8B44AC?style=for-the-badge&logo=avaloniaui&logoColor=white" alt="Avalonia"></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-3DA639?style=for-the-badge&logo=opensourceinitiative&logoColor=white" alt="MIT License"></a>
#

<img src="screenshot/Screenshot.png" alt="Screenshot" width="600">
</div>

## Features

- **Instances** – one entry per emulator or recompile
- **Slot overview** – screenshot, location, hearts, rupees, Gold Skulltulas, etc.
- **Backups** – whole instances, selected slots or a single slot, verified with SHA-256 checksums
- **Transfer** – copy slots between instances with a preview; backed up first, rolled back on errors
- **Load from backup** – restore whole backups or single slots
- **Backup check** – finds damaged backups
- **Export** – a backup as a ZIP file

## Requirements

- [**.NET 10 Runtime**](https://dotnet.microsoft.com/download/dotnet/10.0):

| System | Install |
| --- | --- |
| Windows | Download from the link above, or `winget install Microsoft.DotNet.Runtime.10` |
| Linux | `sudo pacman -S dotnet-runtime` (Arch, CachyOS) · `sudo apt install dotnet-runtime-10.0` (Ubuntu, Debian) · `sudo dnf install dotnet-runtime-10.0` (Fedora) |
| macOS | Installer from the link above (*Arm64* for Apple Silicon, *x64* for Intel), or `brew install --cask dotnet` |

## Installation

Download the file for your system from [**Releases**](../../releases)

| System | File | Start |
| --- | --- | --- |
| Windows | `KokiriSaveManager-win-x64.zip` | Unpack, run `KokiriSaveManager.exe` |
| Linux | `KokiriSaveManager-linux-x64.tar.gz` | `tar -xzf` it, run `KokiriSaveManager/KokiriSaveManager` |
| macOS (Apple Silicon) | `KokiriSaveManager-osx-arm64.zip` | Unpack, move the app to *Applications* |
| macOS (Intel) | `KokiriSaveManager-osx-x64.zip` | Unpack, move the app to *Applications* |

> **macOS:** the app is not signed by Apple. On the first start, allow it under
> **System Settings → Privacy & Security → Open Anyway**.

## Getting started

1. Click **Add instance** and pick the folder with the saves (see below). Give it a name and, optionally, the program.
2. Repeat this for every emulator or recompile you play on.
3. Back up, compare and transfer slots – each card's buttons and a right-click on a slot show what is possible.

## Save locations

The **Saves Path** must point directly at the folder that contains:

```
account.sav
option.sav
slot_00/caption.sav
slot_00/progress.sav
slot_01/…
```

### Emulators

Emulators keep the saves in their own profile. Most of the time, that is `%APPDATA%\Emulator` on Windows, and the  `$XDG_DATA_HOME`, `$XDG_CONFIG_HOME` & `$XDG_CACHE_HOME` directories on Linux and macOS. Without XDG overrides, these should be `~/.local/share/emulator`, `~/.config/emulator` and `~/.cache/emulator`. 

An existing portable `user/` directory always takes priority.
### Recompiles

Recompiles usually keep their saves next to the program, e.g. in a `user/save/…` folder inside the installation directory.

## Data locations

| | Settings | Backups and logs |
| --- | --- | --- |
| Windows | `%APPDATA%\KokiriSaveManager` | `%APPDATA%\KokiriSaveManager` |
| Linux | `~/.config/KokiriSaveManager` | `~/.local/share/KokiriSaveManager` |
| macOS | `~/Library/Application Support/KokiriSaveManager` | `~/Library/Application Support/KokiriSaveManager` |

The backup folder can be moved in the settings (existing backups can be copied over).\
Log files are named `ksm-YYYY-MM-DD.log` and kept for 14 days by default.

## FAQ

**Q: Does it work with the original Nintendo 64 game?**\
A: No – only with the saves of the *Ocarina of Time* Remake for Nintendo Switch 2.

**Q: Something went wrong – what should I do?**\
A: Open the **LOG** console (bottom right) and click *Log folder*. Create a new Issue and attach the log.

**Q: Can I use my backups without the manager?**\
A: Yes. Every backup is a normal folder with the original save files – copy them back by hand if you ever need to.

## Credits

- [Avalonia UI](https://avaloniaui.net) (MIT license)
- [.NET Community Toolkit](https://github.com/CommunityToolkit/dotnet) (MIT license)
- Save format research: [OOT-SW2SE by Traiver](https://github.com/Traiver/OOT-SW2SE) (MIT license)

**Developed with AI:** much of the code was written with Claude Code by Anthropic.

## Disclaimer

Kokiri Save Manager is not affiliated with or endorsed by Nintendo. *The Legend of Zelda* and *Ocarina of Time* are trademarks of Nintendo. No game files or Nintendo assets are included – you need your own saves.

## License

[MIT](LICENSE) © 2026 xVotexX
