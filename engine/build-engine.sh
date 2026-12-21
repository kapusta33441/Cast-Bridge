#!/usr/bin/env bash
set -euo pipefail
[[ "$MSYSTEM" == UCRT64 ]] || exit 2
here="$(cd "$(dirname "$0")" && pwd)"
source_dir="$(realpath "$1")"
build="$2"
for patch in uxplay-output.patch uxplay-mdns-windows.patch; do
  if git -C "$source_dir" apply --check "$here/$patch" 2>/dev/null; then
    git -C "$source_dir" apply "$here/$patch"
  else
    git -C "$source_dir" apply --reverse --check "$here/$patch"
  fi
done
flags="-ffile-prefix-map=\"$(cygpath -am "$source_dir")\"=UxPlay"
cmake -S "$source_dir" -B "$build" -G Ninja -DCMAKE_BUILD_TYPE=Release \
  -DUSE_DNS_SD=OFF -DNO_MARCH_NATIVE=ON "-DCMAKE_C_FLAGS=$flags" "-DCMAKE_CXX_FLAGS=$flags"
cmake --build "$build" --parallel "${JOBS:-5}"
"$build/uxplay.exe" -v
