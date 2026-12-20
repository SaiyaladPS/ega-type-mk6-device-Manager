#!/usr/bin/env bash
# สร้าง .pkg:  packaging/macos.sh <version> <intel|apple-silicon> <โฟลเดอร์ที่มีไฟล์ cmk6>
set -euo pipefail
version=$1 arch=$2 bin=$3
here=$(cd "$(dirname "$0")" && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$here/../out" "$work/usr/local/bin" "$work/usr/local/share/cmk6"
install -m644 "$here/THIRD-PARTY.txt" "$work/usr/local/share/cmk6/"
install -m755 "$bin/cmk6" "$work/usr/local/bin/cmk6"
pkgbuild --root "$work" --identifier io.github.cmk6-manager.cli --version "$version" --install-location / \
  "$here/../out/cmk6-$version-macos-$arch.pkg"
