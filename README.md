# GameStereoRoute

Keep game audio in stereo when a Windows game forcibly opens voice chat on your Bluetooth headphones.

Some games start their chat system at the main menu, even in single-player mode with voice chat turned off. On Bluetooth Classic headphones, that can make everything sound like a phone call. Disabling the hands-free device can leave the games entirely silent.

GameStereoRoute gives the game separate devices for playback and chat. It temporarily changes the Windows audio defaults, leaves the headset enabled, and restores your previous defaults when you stop. It runs as a portable Windows app without needing administrator access or a driver.

<p align="center">
  <img src="docs/gamestereoroute.png" alt="GameStereoRoute with Bluetooth headphones for game audio and laptop speakers and microphone for chat" width="540">
</p>

The software was verified with **DOOM + DOOM II** and **Wasteland 3** on Windows 11, but any game that ships with PlayFab Party might trigger the same issue.

## Quick start

Download `GameStereoRoute.exe` from [Releases](../../releases/latest). It runs on 32-bit and 64-bit Windows without installation. The executable is unsigned, so Windows SmartScreen may warn you the first time you open it.

1. Connect your headphones before opening `GameStereoRoute.exe`. If you connected them afterward, click **Refresh**.
2. Choose the devices, though the defaults should work most of the time.
3. Click **Start routing**. Wait for **Active**, then launch the game. Leave GameStereoRoute open or minimized.
4. Quit the game and click **Stop and restore**, or close GameStereoRoute.

| Setting | What to choose | Example |
| --- | --- | --- |
| **Game audio** | The stereo output you want to hear | Bluetooth headphones |
| **Chat output** | A different playback device | Laptop speakers, a monitor with audio, or a USB sound card |
| **Chat microphone** | A microphone separate from the headphones | Laptop microphone array or USB mic |

GameStereoRoute remembers the selected devices. Review them after connecting or unplugging hardware.

**While routing is active, other apps that use the Windows defaults follow them too.** A call may play through the chat speakers and use the chat microphone.

## How it works

Windows can switch a Bluetooth Classic headset from high-quality A2DP playback to the mono Hands-Free Profile when an app opens the headset mic or starts a playback stream categorized as communications. Moving only the microphone can leave the second trigger in place. [Microsoft documents both triggers](https://learn.microsoft.com/en-us/windows-hardware/drivers/bluetooth/bluetooth-classic-audio). GameStereoRoute sets ordinary playback to **Game audio** and moves both communications defaults to the chat devices you chose. It leaves the ordinary recording default alone.

## Games known to trigger it

The usual cause is [PlayFab Party](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/networking/), Microsoft's voice chat and accessibility service for games. A game that uses it may open the microphone at launch for invites, chat transcription, or UI narration, whether or not you play online. If PlayFab cannot connect, the game may show an error that voice chat and narration were disabled. That does not affect single-player.

| Game | Evidence |
| --- | --- |
| **DOOM + DOOM II** (2024) | Ships PlayFab Party. The [developer confirmed](https://www.doomworld.com/forum/topic/147032-doom-doom-ii-2024-kex-remaster-bug-report-thread/?page=17) that PlayFab engages the microphone. Verified with GameStereoRoute. |
| **Wasteland 3** | Ships PlayFab Party for voice chat and UI narration. Verified with GameStereoRoute. |
| **Forza Horizon 4** | Ships PlayFab Party. [Players report](https://learn.microsoft.com/en-us/answers/questions/4151337/sound-changes-from-stereo-to-mono-when-entering-a) mono audio once the game logs in. |
| **Quake II** (2023), **Heretic + Hexen** | Same engine as DOOM + DOOM II. Players report [poor or missing Bluetooth audio](https://steamcommunity.com/app/2320/discussions/0/6812310424972407875/) and [tie it to PlayFab](https://steamcommunity.com/app/3286930/discussions/0/600786083349972256/). |
| **Age of Mythology: Retold** | Players report [mono audio at the main menu](https://steamcommunity.com/app/1934680/discussions/0/4768836464225529345/) with voice chat off. The cause is not confirmed. |

## GameStereoRoute or StereoKeeper

[StereoKeeper](https://github.com/Avazbek22/StereoKeeper) is another free, open-source tool for the same problem. It works on the Bluetooth side instead of the audio routing. If one does not work with your game, try the other.

## Compatibility and limits

- Designed for Windows 10 and 11 with .NET Framework 4.8.
- **Active** means Windows accepted the selected defaults. A game can still choose its own device or open the headset mic directly.
- With no microphone connected, GameStereoRoute routes only the playback devices.
- The app reads endpoints through Core Audio and writes defaults through the undocumented Windows `IPolicyConfig` interface. Future Windows changes may affect this functionality.

## Troubleshooting

**The sound is still muffled or silent.** Quit the game, check that both chat devices are separate from the headphones, and restart the game after **Active** appears. In the game's audio settings or Windows Volume mixer, remove any explicit headset override for chat. Check whether another app is using the headset mic.

**A device is missing.** Connect and enable it in Windows Sound settings, then click **Refresh**. A Bluetooth headset's stereo and hands-free outputs do not count as two separate devices.

**The status changed while playing.** Windows or another app changed a default. Stop routing, check the connected devices, and start again. GameStereoRoute leaves later manual device selections in place when restoring.

If a previous device is permanently unavailable, close GameStereoRoute, run `mmsys.cpl`, and set your preferred default and default communications devices in the **Playback** and **Recording** tabs. After confirming the settings, rename the pending `restore.txt` file described below so the app can start a fresh session.

## Local data

GameStereoRoute stores device identifiers in `%LOCALAPPDATA%\GameStereoRoute\`. The file `devices.txt` remembers your choices. The file `restore.txt` holds the previous and temporary defaults when a switch is necessary. The app removes it after successful restoration.

The app has no network connection, telemetry, startup task, or background service. To remove it, stop routing, close the app, and delete the executable and its local data folder.

## Build from source

From a Windows PowerShell prompt in the repository root, run

```powershell
.\build.cmd
```

The script uses the C# compiler included with .NET Framework 4.x and writes `GameStereoRoute.exe` to the repository root. It requires no NuGet packages, downloads, or Visual Studio installation. The executable is self-contained apart from the Windows .NET Framework runtime.

## Contributing

The compiler that `build.cmd` uses accepts C# 5 only. Newer syntax such as `?.`, string interpolation, or `out var` fails the build.

`GameStereoRoute.csproj` gives editors code completion and debugging, and enforces the same language limit. It needs the .NET SDK, which downloads the .NET Framework reference assemblies on first use. Releases are always built with `build.cmd`.

There are no automated tests, because the behavior depends on real audio devices. Before opening a pull request, run a full cycle with two playback devices connected. Click **Start routing**, wait for **Active**, click **Stop and restore**, and check in `mmsys.cpl` that your previous defaults are back.

---

By [Mark W. Datysgeld](https://linkedin.com/in/markwd/) · [Mozilla Public License 2.0](LICENSE)
