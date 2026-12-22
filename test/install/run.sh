#!/bin/bash
# Installs Lux OS on a new disk image with the installer of the stick, in a privileged container on a loop device.
# The luxdesign repository is next to this one, as the installer project wants.
# Usage: test/install/run.sh <build output dir> <disk image> <size>
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../.." && pwd)
build=$(cd "$1" && pwd)
disk=$(mkdir -p "$(dirname "$2")" && cd "$(dirname "$2")" && pwd)/$(basename "$2")

mkdir -p "$here/bin"
docker run --rm -v "$repo:/src/luxos:ro" -v "$repo/../luxdesign:/src/luxdesign:ro" -v "$here/bin:/out" -v luxos-install-nuget:/root/.nuget \
  mcr.microsoft.com/dotnet/sdk:10.0 bash -c '
  set -euo pipefail
  mkdir /build
  tar -C /src --exclude=bin --exclude=obj -cf - luxos/installer luxos/test/install luxdesign | tar -C /build -xf -
  dotnet publish /build/luxos/test/install/install-disk.cs -r linux-arm64 --self-contained -o /out -v quiet' 
docker build -q -t luxos-install "$here" >/dev/null

rm -f "$disk"
truncate -s "$3" "$disk"
docker run --rm --privileged \
  -v "$here/bin:/installer:ro" \
  -v "$build:/medium:ro" \
  -v "$(dirname "$disk"):/disks" \
  luxos-install bash -c "
    set -euo pipefail
    mount -t devtmpfs devtmpfs /dev
    mkdir -p /stick /work
    loop=\$(losetup --find --show --partscan /disks/$(basename "$disk"))
    trap 'losetup -d \$loop' EXIT
    /installer/install-disk \$loop /medium/luxos-slot.raw /medium/grub.cfg /stick /work"
