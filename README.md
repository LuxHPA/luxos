# Lux OS

Lux OS is the appliance operating system of the Lux High Precision Audio suite:
a closed Debian 13 (trixie) system for amd64 PCs that runs LuxDSP, LuxPlayer and
a media server.

## Layout

| Path | Content |
|---|---|
| `image/` | mkosi project of the system image |
| `build/` | Toolchain container and build script |
| `test/qemu/` | QEMU boot tests of the system image |

## System image

The image is built with [mkosi](https://github.com/systemd/mkosi) from a pinned
snapshot of snapshot.debian.org, plus the Docker and NVIDIA Debian repositories
(`image/mkosi.sandbox/etc/apt/sources.list.d/mkosi.sources`).

- Debian kernel 6.12 with `preempt=full`, reduced to the modules listed in
  `image/kernel-modules.list` and their dependencies.
- ZFS (`zfs-dkms`) and NVIDIA open kernel modules built with DKMS during the
  build (`image/mkosi.build.chroot`) and installed as the `lux-kernel-modules`
  package; compilers and headers stay in the build overlay.
- Root file system: a read-only, zstd-compressed squashfs.
- `/var` is an overlay with its upper layer in RAM and `/tmp` is a tmpfs: their
  changes disappear at every reboot.
- The data partition (`luxdata`, ext4) is mounted on `/data` by the initrd and
  holds the persistent state: `/var/lib/docker`, `/var/lib/containerd`,
  `/var/lib/lux` and the NetworkManager connections
  (`image/mkosi.extra/etc/fstab`).
- The machine ID is generated at every boot.
- The disk image produced by `image/mkosi.repart` is a test disk with ESP, BIOS
  boot, root and data partitions, bootable with GRUB from BIOS and UEFI.

### Build

Requirements: Docker with linux/amd64 emulation.

```sh
build/build-image.sh <output dir>
```

The build runs in the `luxos-build` container and keeps its caches in the
`luxos-build-cache` Docker volume. The output directory receives the disk image
`luxos.raw`, the split partitions (the root squashfs is
`luxos.root-x86-64.raw`), kernel, initrd and the package manifest.

### Test

```sh
build/build-image.sh <output dir> --extra-tree=/src/test/image-overlay --kernel-command-line=console=ttyS0,115200
test/qemu/run.sh <output dir>/luxos.raw bios <work dir>
test/qemu/run.sh <output dir>/luxos.raw uefi <work dir>
```

The test overlay adds a root autologin on the serial console. The tests boot
the image in QEMU with SeaBIOS or OVMF and check the read-only root, transient
and persistent storage across a reboot, Docker, ZFS, the NVIDIA stack and ALSA.
