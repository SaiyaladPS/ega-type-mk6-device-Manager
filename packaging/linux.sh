#!/usr/bin/env bash
# สร้าง .deb และ .tar.gz:  packaging/linux.sh <version> <amd64|arm64> <โฟลเดอร์ที่มีไฟล์ cmk6>
set -euo pipefail
version=$1 arch=$2 bin=$3
here=$(cd "$(dirname "$0")" && pwd)
out=$here/../out
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$out"

root=$work/deb
install -Dm755 "$bin/cmk6" "$root/usr/bin/cmk6"
install -Dm644 "$here/70-cmk6.rules" "$root/usr/lib/udev/rules.d/70-cmk6.rules"
install -Dm644 "$here/THIRD-PARTY.txt" "$root/usr/share/doc/cmk6/copyright"
mkdir -p "$root/DEBIAN"
cat > "$root/DEBIAN/control" <<EOF
Package: cmk6
Version: $version
Architecture: $arch
Maintainer: CMK6 Manager <noreply@github.com>
Depends: libc6, libgcc-s1, libstdc++6, libudev1
Section: utils
Priority: optional
Description: RGB light control for the EGA TYPE CMK6 keyboard
EOF
cat > "$root/DEBIAN/postinst" <<'EOF'
#!/bin/sh
if command -v udevadm >/dev/null; then
  udevadm control --reload-rules || true
  udevadm trigger --subsystem-match=hidraw || true
fi
EOF
chmod 755 "$root/DEBIAN/postinst"
dpkg-deb --root-owner-group --build "$root" "$out/cmk6-$version-linux-$arch.deb"

tar_dir=$work/cmk6-$version
install -Dm755 "$bin/cmk6" "$tar_dir/cmk6"
install -m644 "$here/70-cmk6.rules" "$here/THIRD-PARTY.txt" "$tar_dir/"
cat > "$tar_dir/install.sh" <<'EOF'
#!/bin/sh
# ติดตั้งสำหรับ Linux ที่ไม่ใช้ .deb:  sudo ./install.sh
set -e
cd "$(dirname "$0")"
install -Dm755 cmk6 /usr/local/bin/cmk6
install -Dm644 70-cmk6.rules /etc/udev/rules.d/70-cmk6.rules
udevadm control --reload-rules && udevadm trigger --subsystem-match=hidraw
echo "ติดตั้งแล้ว ลองสั่ง: cmk6 info"
EOF
chmod 755 "$tar_dir/install.sh"
tar -C "$work" --owner=0 --group=0 -czf "$out/cmk6-$version-linux-$arch.tar.gz" "cmk6-$version"
