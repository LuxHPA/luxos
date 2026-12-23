#!/bin/bash
# Builds the installation stick of Lux OS, a hybrid ISO image that boots with BIOS and UEFI from a USB stick or an
# optical drive. It carries the system slot of a build-image.sh output, which the stick installs, and its live system,
# which serves the installation page; its FAT partition LUXOS-NET holds the example of network.txt. The library
# repository luxdesign is cloned next to this one. $LUXOS_CACHE names the folder of the luxos-build-cache volume of
# this build, as for build-image.sh.
# Usage: build/build-iso.sh <build-image.sh output dir> <iso file> [extra mkosi arguments of the live system...]
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
slot=$(cd "$1" && pwd)
iso=$(mkdir -p "$(dirname "$2")" && cd "$(dirname "$2")" && pwd)/$(basename "$2")
shift 2
cache=/cache${LUXOS_CACHE:+/$LUXOS_CACHE}

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# The installation page, self-contained, with the licenses of the .NET runtime inside it, of the Geist fonts and of the
# Lucide icons
mkdir -p "$work/installer"
docker run --rm -v "$repo:/src/luxos:ro" -v "$repo/../luxdesign:/src/luxdesign:ro" -v "$work/installer:/out" \
  -v luxos-install-nuget:/root/.nuget mcr.microsoft.com/dotnet/sdk:10.0 bash -c '
  set -euo pipefail
  mkdir /build
  tar -C /src --exclude=bin --exclude=obj -cf - luxos/installer luxdesign | tar -C /build -xf -
  dotnet publish /build/luxos/installer/LuxOs.Installer/LuxOs.Installer.csproj -c Release -r linux-x64 --self-contained \
    -p:DebugType=embedded -o /out/usr/lib/luxos-installer -v quiet
  licenses=/out/usr/share/doc/luxos-installer/licenses
  mkdir -p "$licenses/dotnet" "$licenses/geist" "$licenses/lucide"
  cp /build/luxdesign/LuxHPA.Design/Fonts/OFL.txt "$licenses/geist/"
  cp /build/luxdesign/LuxHPA.Design/Icons/lucide/LICENSE "$licenses/lucide/"
  cp /usr/share/dotnet/LICENSE.txt /usr/share/dotnet/ThirdPartyNotices.txt "$licenses/dotnet/"
  chmod -R u=rwX,go=rX /out'

docker build --platform linux/arm64 -t luxos-build "$repo/build"
docker volume create luxos-build-cache >/dev/null

container=(docker run --rm --privileged --platform linux/arm64 -v "$repo:/src:ro" -v luxos-build-cache:/cache)
mkosi=(
  --workspace-directory="$cache/workspace"
  --package-cache-directory=/cache/packages
  --incremental=yes
  --force
)

"${container[@]}" --entrypoint mkdir luxos-build -p "$cache/stick-initrd" "$cache/stick" "$cache/workspace"
"${container[@]}" luxos-build --directory=/src/stick/initrd --output-directory="$cache/stick-initrd" \
  --cache-directory="$cache/incremental-stick-initrd" "${mkosi[@]}" build
"${container[@]}" -v "$work/installer:/installer:ro" luxos-build --directory=/src/stick --output-directory="$cache/stick" \
  --cache-directory="$cache/incremental-stick" --extra-tree=/installer:/ "${mkosi[@]}" "$@" build

rm -f "$iso"
"${container[@]}" -v "$slot:/slot:ro" -v "$(dirname "$iso"):/output" -e STICK="$cache/stick/stick" \
  -e INITRD="$cache/stick-initrd/initrd.cpio.zst" -e ISO="$(basename "$iso")" --entrypoint bash luxos-build -c '
  set -euo pipefail
  root=$(mktemp -d)
  boot=$(mktemp -d)
  mkdir -p "$root/live" "$root/boot/grub" "$root/.luxos"

  # The medium: the slot image as the installation page reads it, and the live system
  cp /slot/luxos-slot.raw /slot/luxos-slot.raw.sha256 /slot/grub.cfg "$root/"
  cp "$STICK/boot/vmlinuz" "$STICK/boot/kernel.cfg" "$root/live/"
  cp "$INITRD" "$root/live/initrd.img"
  mksquashfs "$STICK" "$root/live/root.squashfs" -comp xz -noappend -quiet -e boot

  # GRUB finds the medium by a file of this build alone, whatever the firmware and the device
  marker=$(cat /proc/sys/kernel/random/uuid)
  touch "$root/.luxos/$marker"
  cat >"$boot/early.cfg" <<CFG
search --no-floppy --set=root --file /.luxos/$marker
set prefix=(\$root)/boot/grub
CFG
  cat >"$root/boot/grub/grub.cfg" <<'\''CFG'\''
set timeout=0
source /live/kernel.cfg
linux /live/vmlinuz $lux_cmdline
initrd /live/initrd.img
boot
CFG
  modules="iso9660 part_gpt part_msdos search search_fs_file normal linux configfile test echo"
  grub-mkimage -O i386-pc-eltorito -p /boot/grub -c "$boot/early.cfg" -o "$root/boot/grub/eltorito.img" biosdisk $modules
  grub-mkimage -O x86_64-efi -p /boot/grub -c "$boot/early.cfg" -o "$boot/BOOTX64.EFI" $modules fat all_video

  # The EFI partition, and its tree in the ISO file system as well, where tools that copy the ISO to a stick look for it
  mkdir -p "$root/EFI/BOOT"
  cp "$boot/BOOTX64.EFI" "$root/EFI/BOOT/"
  mkfs.vfat -C -n LUXOSEFI "$boot/efi.img" 4096 >/dev/null
  mmd -i "$boot/efi.img" ::/EFI ::/EFI/BOOT
  mcopy -i "$boot/efi.img" "$boot/BOOTX64.EFI" ::/EFI/BOOT/BOOTX64.EFI
  mkfs.vfat -C -n LUXOS-NET "$boot/net.img" 8192 >/dev/null
  mcopy -i "$boot/net.img" /src/installer/network.txt.example ::/network.txt.example

  # The ISO 9660 file system with El Torito images for BIOS and UEFI, and a GPT that shows the EFI and FAT partitions
  # appended to it on a USB stick, behind an MBR that boots GRUB from the BIOS
  xorriso -as mkisofs -o "/output/$ISO" -V LUXOS -r -J -joliet-long -iso-level 3 \
    --grub2-mbr /usr/lib/grub/i386-pc/boot_hybrid.img --protective-msdos-label -partition_cyl_align off \
    -partition_offset 16 --mbr-force-bootable \
    -append_partition 2 28732ac11ff8d211ba4b00a0c93ec93b "$boot/efi.img" \
    -append_partition 3 a2a0d0ebe5b9334487c068b6b72699c7 "$boot/net.img" \
    -appended_part_as_gpt -iso_mbr_part_type a2a0d0ebe5b9334487c068b6b72699c7 \
    -c /boot/boot.catalog -b /boot/grub/eltorito.img -no-emul-boot -boot-load-size 4 -boot-info-table --grub2-boot-info \
    -eltorito-alt-boot -e --interval:appended_partition_2:all:: -no-emul-boot \
    "$root"
  rm -rf "$root" "$boot"'
