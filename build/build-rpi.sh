#!/bin/bash
# Builds Lux OS for the Raspberry Pi in the luxos-build container. The output holds luxos-rpi.img.xz, the image
# of the card, and the images of its system slot and of its boot partition, luxos-rpi-system.img and luxos-rpi-boot.img,
# for build-bundle.sh. The system carries Admin, LuxPlayer from its latest public release, or from the one of
# $LUXPLAYER_VERSION, and the CA certificate that verifies the update bundles, $LUXOS_KEYS/ca.cert.pem (keys/ of the
# repository by default). The library repositories luxdesign and luxapi are cloned next to this one. $LUXOS_CACHE is
# explained in common.sh.
# Usage: build/build-rpi.sh <version> <output dir> [extra mkosi arguments of the system...]
set -euo pipefail

. "$(dirname "$0")/common.sh"
version=$1
output=$(mkdir -p "$2" && cd "$2" && pwd)
shift 2
check_version "$version"

work=$(mktemp -d)
trap 'rm -rf "${work:?}"' EXIT
prepare_container rpi rpi-initrd

mkdir -p "$work/programs/usr/lib/lux/luxplayer"
"${container[@]}" -v "$work/programs/usr/lib/lux/luxplayer:/luxplayer" -e VERSION="${LUXPLAYER_VERSION:-}" \
  --entrypoint bash luxos-build -c '
  set -euo pipefail
  releases=https://github.com/LuxHPA/luxplayer/releases
  archive=luxplayer-linux-arm64.tar.gz
  if [[ -z $VERSION ]]; then
    VERSION=$(basename "$(curl -fsSL -o /dev/null -w "%{url_effective}" "$releases/latest")")
  fi
  cd /luxplayer
  curl -fsSL -o /SHA256SUMS "$releases/download/$VERSION/SHA256SUMS"
  if ! grep "  $archive\$" /SHA256SUMS >/archive.sha256; then
    echo "The release $VERSION of LuxPlayer has no $archive" >&2
    exit 1
  fi
  curl -fsSL -O "$releases/download/$VERSION/$archive"
  sha256sum -c /archive.sha256
  echo "$VERSION" >version'

publish panel/LuxOs.Panel/LuxOs.Panel.csproj linux-arm64 "$work/programs" usr/lib/lux/panel luxos-panel -p:Version="$version"
publish installer/LuxOs.Network.Tool/LuxOs.Network.Tool.csproj linux-arm64 "$work/programs" usr/lib/luxos-network luxos-network

build_stage rpi rpi-
container+=(-v "$work/programs:/programs:ro" -v "$output:/output")
mkosi_build rpi "$cache/rpi" incremental-rpi \
  --extra-tree="$cache/rpi-stage:/" \
  --extra-tree=/programs:/ \
  --image-version="$version" \
  "$@"

"${container[@]}" -e SYSTEM="$cache/rpi/luxos-rpi" --entrypoint bash luxos-build -c '
  set -euo pipefail
  cd "$(mktemp -d)"
  boot=/output/luxos-rpi-boot.img
  system=/output/luxos-rpi-system.img
  rm -f "$boot" "$system"

  mksquashfs "$SYSTEM" "$system" -comp zstd -Xcompression-level 19 -noappend -quiet -e boot
  if (($(stat -c %s "$system") > 768 << 20)); then
    echo "The system does not fit its slot" >&2
    exit 1
  fi

  mkfs.vfat -C -F 32 -n LUXBOOT "$boot" $((128 << 10)) >/dev/null
  mcopy -s -i "$boot" "$SYSTEM"/boot/* ::/
  # A FAT32 file system this small has clusters of one sector
  mkfs.vfat -C -F 32 -s 1 -n LUXPLAYER firmware.img $((64 << 10)) >/dev/null
  truncate -s 0 config.txt
  mcopy -i firmware.img /src/rpi/firmware/autoboot.txt config.txt "$SYSTEM"/boot/{bootcode.bin,start4.elf} \
    /src/installer/network.txt.example ::/
  truncate -s 512M data.img
  mkfs.ext4 -q -T default -L luxdata data.img

  # The space before partition 1 and between the partitions, the partitions themselves and nothing after the last one
  truncate -s 2375M luxos-rpi.img
  sfdisk --quiet luxos-rpi.img </src/rpi/partitions.sfdisk
  write() {
    dd if="$2" of=luxos-rpi.img bs=1M conv=notrunc,sparse status=none \
      seek=$(($(partx --noheadings --output START --nr "$1" luxos-rpi.img) / 2048))
  }
  write 1 firmware.img
  write 2 "$boot"
  write 5 "$system"
  write 7 data.img
  sfdisk --list luxos-rpi.img
  xz -T0 -c luxos-rpi.img >/output/luxos-rpi.img.xz
  ls -l /output'
