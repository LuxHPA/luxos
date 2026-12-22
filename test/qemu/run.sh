#!/bin/bash
# Boots a Lux OS disk image in QEMU and runs the system image checks.
# Usage: test/qemu/run.sh <image.raw> <bios|uefi> <work dir>
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
image=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
work=$(mkdir -p "$3" && cd "$3" && pwd)

docker build -q -t luxos-build-qemu "$here" >/dev/null
docker run --rm \
  -v "$here:/test:ro" \
  -v "$(dirname "$image"):/images:ro" \
  -v "$work:/work" \
  luxos-build-qemu \
  python3 -u /test/system-image-test.py "/images/$(basename "$image")" "$2" /work
