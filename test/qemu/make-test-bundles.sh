#!/bin/bash
# Makes the update bundles of the A/B test from a built slot image, and a disk image that carries them into the VM:
#   good.raucb       the slot with a new /etc/issue and a new system user;
#   unhealthy.raucb  the same slot with a health check that always fails and a health timeout of 300 seconds.
# Usage: test/qemu/make-test-bundles.sh <build output dir> <work dir>
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../.." && pwd)
build=$(cd "$1" && pwd)
work=$(mkdir -p "$2" && cd "$2" && pwd)

docker run --rm --privileged --platform linux/arm64 -v "$build:/build:ro" -v "$work:/work" --entrypoint bash luxos-build -c '
  set -euo pipefail
  root=$(mktemp -d)/root
  unsquashfs -q -d "$root" /build/luxos-slot.raw
  echo "Lux OS, updated slot" >"$root/etc/issue"
  echo "luxslot:x:951:951:Lux slot test:/nonexistent:/usr/sbin/nologin" >>"$root/etc/passwd"
  echo "luxslot:!*:20000::::::" >>"$root/etc/shadow"
  echo "luxslot:x:951:" >>"$root/etc/group"
  echo "g luxslot 951" >>"$root/usr/lib/sysusers.d/00-lux-image.conf"
  echo "u luxslot 951:951 \"Lux slot test\" /nonexistent /usr/sbin/nologin" >>"$root/usr/lib/sysusers.d/00-lux-image.conf"
  mksquashfs "$root" /work/good.raw -comp xz -noappend -quiet

  printf "#!/bin/sh\nexit 1\n" >"$root/usr/lib/lux/health.d/50-unhealthy"
  chmod +x "$root/usr/lib/lux/health.d/50-unhealthy"
  mkdir -p "$root/usr/lib/systemd/system/lux-health.service.d"
  printf "[Service]\nEnvironment=LUX_HEALTH_TIMEOUT=300\n" >"$root/usr/lib/systemd/system/lux-health.service.d/50-test.conf"
  mksquashfs "$root" /work/unhealthy.raw -comp xz -noappend -quiet
  rm -rf "$root"'

"$repo/build/build-bundle.sh" "$work/good.raw" "$work/bundles/good.raucb" test-good
"$repo/build/build-bundle.sh" "$work/unhealthy.raw" "$work/bundles/unhealthy.raucb" test-unhealthy
rm "$work/good.raw" "$work/unhealthy.raw"

docker run --rm --platform linux/arm64 -v "$work:/work" --entrypoint bash luxos-build -c '
  rm -f /work/bundles.img
  mkfs.ext4 -q -L luxbundles -d /work/bundles /work/bundles.img $(( $(du -sm /work/bundles | cut -f1) + 256 ))M'
rm -r "$work/bundles"
