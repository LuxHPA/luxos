#!/bin/bash
# Boots an installed Lux OS disk image in QEMU and runs a test: system-image-test.py by default, update-test.py with
# the disk image of the test bundles in the same folder as the disk, or stick-test.py with the ISO of the installation
# stick in place of the disk. For the Raspberry Pi it takes the image of the card, and rpi in place of the firmware.
# Usage: test/qemu/run.sh <disk.raw|stick.iso|luxos-rpi.img.xz> <bios|uefi|rpi> <work dir> [update <bundles.img> | stick]
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
image=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
work=$(mkdir -p "$3" && cd "$3" && pwd)
test=(system-image-test.py)
if [[ ${4:-} == update ]]; then
  test=(update-test.py "/images/$(basename "$5")")
elif [[ ${4:-} == stick ]]; then
  test=(stick-test.py)
fi

docker build -q -t luxos-build-qemu "$here" >/dev/null
docker run --rm \
  -v "$here:/test:ro" \
  -v "$here/../image-overlay:/image-overlay:ro" \
  -v "$(dirname "$image"):/images:ro" \
  -v "$work:/work" \
  luxos-build-qemu \
  python3 -u "/test/${test[0]}" "/images/$(basename "$image")" "$2" /work "${test[@]:1}"
