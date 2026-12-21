# Third-party notices

The [MIT license](LICENSE) covers the original CastBridge launcher, installer, artwork and tooling. The launcher uses Windows and the system .NET Framework, starts UxPlay as a separate executable and reads its console output. Both packages include the native runtime.

## Bundled UxPlay and Windows patches

- [UxPlay 1.74](https://github.com/FDH2/UxPlay/tree/0555e0e3a8e910443940a5be53c42fcaa813341c), including the RPiPlay work of Florian Draschbacher (2019) and modifications by F. Duncanh (2021–23) and contributors. The change to uxplay.cpp in [uxplay-output.patch](engine/uxplay-output.patch) disables Windows stdout buffering for status updates. It is licensed under [GPL-3.0-or-later](engine/LICENSE-UxPlay-GPL-3.0.txt).
- The internal mDNS responder, copyright 2026 kgbook. [uxplay-mdns-windows.patch](engine/uxplay-mdns-windows.patch) changes route selection and Windows packet source selection under [LGPL-2.1-or-later](engine/LICENSE-mDNS-LGPL-2.1.txt). Both modifications date from 2026-12-19.
- UxPlay includes [llhttp](engine/LICENSE-llhttp.txt), playfair and fairplay_v2. See the upstream tree for individual copyright and license headers. The patched executable is distributed under GPL v3 or later.

## Shared libraries and tools

[Component list](runtime/components.csv) maps each bundled executable, DLL and plugin to its source and package license declarations. The release includes [MSYS2 license files](runtime/share/licenses/) and the [LGPL v2.1 text](engine/LICENSE-mDNS-LGPL-2.1.txt). Package declarations may cover additional tools.

- GStreamer 1.28.10, selected plugins, GLib, libplist, libintl and libiconv use LGPL terms. See the source files for individual notices.
- This software uses libraries from [FFmpeg](https://ffmpeg.org/) under LGPL v2.1 or later. Unmodified FFmpeg 9.1 is built as shared libraries with H.264, AAC and ALAC decoders using [these options](engine/build-ffmpeg.sh). The GPL and nonfree options are disabled.
- OpenSSL uses Apache 2.0. GCC runtime libraries include the GCC Runtime Library Exception. See the packaged licenses for winpthreads, ORC, PCRE2, libffi and zlib.
- Users may replace compatible shared libraries, modify them and reverse engineer for debugging such modifications. Stop CastBridge before replacing files. See [build instructions](docs/BUILD.md) for rebuilding and relinking.

## Source distribution

Provide **CastBridge-1.0.0-rc.3-source.zip** alongside either binary at the same download location at no additional charge, or include it on the same physical medium. It contains the launcher, installer, scripts, patches, pristine UxPlay and FFmpeg sources and matching MSYS2 source packages with recipes. Preserve this notice and the licenses. See [UxPlay](https://github.com/FDH2/UxPlay), [GStreamer](https://gstreamer.freedesktop.org/) and [MSYS2 sources](https://repo.msys2.org/mingw/sources/). Assess codec patent requirements for the intended use and jurisdiction separately.

The installer is built with Inno Setup 6.7.4. Its embedded setup and uninstall engine retains the upstream Inno Setup license. See https://jrsoftware.org/inno-setup/.

