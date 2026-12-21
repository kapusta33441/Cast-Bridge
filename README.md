# CastBridge

[Русский](README.ru.md) · [Build and test](docs/BUILD.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

CastBridge receives iPhone screen mirroring and audio on a Windows PC. The desktop app controls a separate [UxPlay](https://github.com/FDH2/UxPlay) process. GStreamer displays the video in a separate window and plays audio through the Windows output device.

![CastBridge receiver in English, dark theme](docs/dark.png)

| Stream preferences | Diagnostics |
| --- | --- |
| ![Dark settings](docs/settings-dark.png) | ![Dark diagnostics](docs/diagnostics-dark.png) |

These are captures of the WPF application. The local address is masked for publication.

## Features

- View the advertised IPv4 address, connection status and device name when available.
- Request 720p, 1080p or 1440p at up to 30 or 60 fps. Audio can be switched off.
- Choose English or Russian and a light, dark or system theme.
- Optionally launch at sign-in, start reception automatically and minimize to the tray.
- Review up to 500 recent log lines, copy, clear or export them as UTF-8 text.

## Install

Use Windows 10 or 11 x64 with .NET Framework 4.8 or later. Both packages include UxPlay, GStreamer and FFmpeg decoders. Installation works offline without MSYS2.

- Run `*-setup.exe` and open CastBridge from Start.
- Alternatively extract the entire `*-portable.zip` into a fresh directory and open `CastBridge.exe`. Keep the runtime directory with the app. Preferences and cache stay in the user profile.

Close older versions first. Windows may request firewall access again for the new engine path.

## Mirror an iPhone

Connect the phone to the same router as your PC. The PC may use Ethernet. Click **Start**, wait for **Waiting for connection**, then open **Control Center → Screen Mirroring** on iPhone and tap the receiver name. End the session with **Stop Mirroring** on the phone or **Stop** on the PC. Closing CastBridge ends reception. If enabled, minimizing leaves the app running in the tray.

Use a trusted network. This configuration accepts connections without a PIN. If prompted, allow the UxPlay executable on the trusted network. [Apple mirroring instructions](https://support.apple.com/102661).

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Missing engine or plugins | Check antivirus quarantine and SHA256SUMS.txt. Reinstall or extract the complete archive into a fresh directory. |
| Waiting but absent on iPhone | Compare the displayed address with the phone's Wi-Fi subnet. Check client isolation, multicast DNS, VPN routes and Windows Firewall rules for uxplay.exe. The Windows patch chooses the preferred eligible IPv4 default route. A full-tunnel VPN may change that route. |
| Receiver exits or no media | Review the highlighted errors. Check the Windows audio device. Try a video you recorded in Photos. Some services limit protected playback. Lower the requested resolution if playback stutters. |
| Old receiver still active | Stop the previous UxPlay instance. A second CastBridge launch restores the existing window. |

## Build and remove

See [build instructions](docs/BUILD.md). Distribute the matching source archive and retain the license files alongside the binaries.

To remove the app, turn off launch at sign-in, exit CastBridge and remove the extracted or installed folder and its Start menu shortcut. Remove `%LOCALAPPDATA%\CastBridge` to erase preferences.

## Credits and license

Thanks to the UxPlay maintainers, the original RPiPlay contributors, GStreamer and MSYS2. CastBridge is an independent project. Apple, iPhone and AirPlay are trademarks of Apple Inc. The launcher and installer use the [MIT license](LICENSE). The [engine patches](THIRD_PARTY_NOTICES.md) retain their respective GPL and LGPL terms.
