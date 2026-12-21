#!/usr/bin/env bash
set -euo pipefail
[[ "$MSYSTEM" == UCRT64 ]] || exit 2
archive="$(realpath "$1")"
mkdir -p "$2"
cd "$2"
echo "1a4d394ae63d190a526cd052eb4415c156b5c5e2df37efab41a7de0b8fde2433  $archive" | sha256sum -c -
if [[ ! -f ffmpeg-9.1/configure ]]; then
  tar -xf "$archive"
fi
cd ffmpeg-9.1
./configure --prefix=/castbridge --target-os=mingw32 --arch=x86_64 --cpu=x86-64 \
  --disable-static --enable-shared --disable-doc --disable-programs --disable-debug \
  --disable-everything --disable-autodetect --disable-network --disable-avdevice \
  --enable-decoder=h264,aac,alac --enable-parser=h264,aac --enable-bsf=h264_mp4toannexb
make -j"${JOBS:-6}"
make DESTDIR="$(pwd)/../stage" install-libs
