#!/usr/bin/env bash
# Developer build only. Run from the project root in MSYS2 UCRT64.
set -euo pipefail
[[ "$MSYSTEM" == UCRT64 ]] || exit 2
mkdir -p upstream build
rev=0555e0e3a8e910443940a5be53c42fcaa813341c
if [[ ! -f upstream/UxPlay.tar.gz ]]; then
  git init build/upstream-git
  git -C build/upstream-git fetch --depth 1 https://github.com/FDH2/UxPlay.git "$rev"
  git -C build/upstream-git archive --prefix=UxPlay/ --format=tar.gz "$rev" > upstream/UxPlay.tar.gz
fi
while read -r hash file || [[ -n "$file" ]]; do
  [[ -f upstream/$file ]] && continue
  case "$file" in
    mingw-*.src.tar.zst) url=https://repo.msys2.org/mingw/sources/$file ;;
    ffmpeg-*.tar.xz) url=https://ffmpeg.org/releases/$file ;;
    *) exit 1 ;;
  esac
  curl --fail --location --retry 3 "$url" -o "upstream/$file"
done < engine/sources.sha256
(cd upstream && sha256sum -c ../engine/sources.sha256)
tar -xf upstream/UxPlay.tar.gz -C build
git init build/UxPlay
bash engine/build-engine.sh build/UxPlay build/native
bash engine/build-ffmpeg.sh upstream/ffmpeg-9.1.tar.xz build/codecs
powershell.exe -NoProfile -File scripts/Runtime.ps1 -MsysRoot "$(cygpath -w /)" \
  -Engine build/native/uxplay.exe -CodecBin build/codecs/stage/castbridge/bin -Destination build/runtime
