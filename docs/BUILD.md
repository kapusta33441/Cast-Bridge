# Building CastBridge on Windows x64

End users only need the installer or the extracted portable ZIP. The following steps are for maintainers. Run `Build.cmd` in Windows PowerShell for offline WPF compilation and unit tests (.NET Framework 4.8, Windows 10/11). Use a clean checkout and a short writable path.

## Native dependencies

In MSYS2 UCRT64, install the build tools and native packages. For this release, match the package revisions in runtime/components.csv and engine/sources.sha256. MSYS2 rolls forward. Use matching archived packages or rebuild the corresponding source packages with makepkg-mingw in UCRT64 when versions differ. For a dependency upgrade, review licenses, update the source lock and retest. The release build rejects unmatched package versions.

```bash
pacman -S --needed git make perl diffutils curl tar mingw-w64-ucrt-x86_64-{gcc,cmake,ninja,pkgconf,nasm,openssl,libplist,gstreamer,gst-plugins-base,gst-plugins-good,gst-plugins-bad,gst-libav}
bash engine/setup-uxplay.sh
```

The source ZIP includes upstream/ with original archives. From Git, missing archives are fetched from GitHub, FFmpeg and MSYS2. The script verifies SHA-256 hashes, extracts UxPlay, applies both patches, rebuilds it with CMake and builds shared FFmpeg libraries. scripts/Runtime.ps1 follows PE imports and adds the plugin set, scanner, inventory and notices under build/runtime. Use a fresh build directory when changing versions. To relink modified versions, edit the extracted sources and rerun the respective build scripts and Runtime.ps1 with the arguments in setup-uxplay.sh. Keep your modified sources with the build.

## Packaging

Install Inno Setup 6.7.4 for maintainers and pass -InnoCompiler with the absolute path to ISCC.exe, or set INNO_COMPILER. No compiler is needed by end users. From PowerShell run ` .\Build.cmd -Release -Integration` with no other UxPlay process running. Integration starts the receiver twice on the LAN. Omit -Integration for offline packaging. The script compiles the Inno Setup wizard and writes portable, installer, corresponding source and SHA256SUMS.txt under dist. Use -Sources to select a different archive directory relative to the repository. Tags must match VERSION with a v prefix. CI stores artifacts for review.

## Manual tests

Verify the receiver name appears in iPhone Control Center. Mirror a local video with audio, rotate the device, disconnect, then reconnect. Repeat with audio off and verify stop, window close and tray restore. Check the app at 100%, 150% and 200% display scaling. Compare the mDNS address with the LAN subnet on a multi-adapter computer. Check both languages, light/dark/system themes, login launch, and log export.

## Кратко по-русски

Для сборки из архива исходников подготовьте MSYS2 UCRT64 с указанными выше версиями пакетов. Выполните команды из раздела Native dependencies в корне проекта, затем в PowerShell запустите ` .\Build.cmd -Release -Integration`. Обычному пользователю достаточно установщика или распакованной portable-версии.

