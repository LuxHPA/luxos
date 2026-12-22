# Lux OS

Lux OS is the appliance operating system of the Lux High Precision Audio suite:
a closed Debian 13 (trixie) system for amd64 PCs that runs LuxDSP, LuxPlayer and
a media server.

## Layout

| Path | Content |
|---|---|
| `image/` | mkosi project of the system image |
| `build/` | Toolchain container, build and signing scripts |
| `installer/` | Installation page of the stick |
| `test/install/` | Installation of the system on a disk image with the installer |
| `test/qemu/` | QEMU boot and update tests of the installed system |

## System image

The image is built with [mkosi](https://github.com/systemd/mkosi) from a pinned
snapshot of snapshot.debian.org, plus the Docker and NVIDIA Debian repositories
(`image/mkosi.sandbox/etc/apt/sources.list.d/mkosi.sources`).

- Debian kernel 6.12 with `preempt=full`, reduced to the modules listed in
  `image/kernel-modules.list` and their dependencies.
- ZFS (`zfs-dkms`) and NVIDIA open kernel modules built with DKMS during the
  build (`image/mkosi.build.chroot`) and installed as the `lux-kernel-modules`
  package; compilers and headers stay in the build overlay.
- Root file system: a read-only, xz-compressed squashfs, which holds the kernel
  and the initrd in `/boot` as well.
- `/var` is an overlay with its upper layer in RAM and `/tmp` is a tmpfs: their
  changes disappear at every reboot.
- The data partition (`luxdata`, ext4) is mounted on `/data` by the initrd and
  holds the persistent state: `/var/lib/docker`, `/var/lib/containerd`,
  `/var/lib/lux`, `/var/lib/samba` (seeded from the image), the music in
  `/srv/music` and the RAUC status (`image/mkosi.extra/etc/fstab`).
- `/etc` is an overlay with its upper layer in `/data/etc`: what is written
  there persists (machine ID, hostname, time zone, mount units, Samba, users,
  ZFS cache, NetworkManager connections), while the files nobody changed come
  from the booted slot. The users and groups of the image are added again at
  every boot by systemd-sysusers. ZFS imports the pools from
  `/etc/zfs/zpool.cache`, and scans the disks when there is none.
- `/srv/music` is a shared mount point: disks and shares mounted under it
  appear in the containers that bind it with `rslave`.
- OpenSSH is installed and disabled; it makes its host keys at its first start.

## System disk

| # | Name | Size | Content |
|---|---|---|---|
| 1 | `luxbios` | 1 MiB | GRUB for the BIOS |
| 2 | `luxefi` | 256 MiB | GRUB for UEFI |
| 3 | `luxboot` | 64 MiB | ext4: `grub/grub.cfg`, `grub/grubenv`, `grub/known.env` |
| 4 | `luxsystem-a` | 4 GiB | system slot A |
| 5 | `luxsystem-b` | 4 GiB | system slot B |
| 6 | `luxdata` | rest | ext4: persistent data |

The installer (`installer/`) writes the table, slot A, GRUB for both
firmwares, `image/grub.cfg` and the first grubenv.

### Boot

GRUB (`image/grub.cfg`) picks the slot with the RAUC variables in grubenv
(`ORDER`, `A_OK`, `A_TRY`, `B_OK`, `B_TRY`), three tries per slot, and passes
`root=PARTUUID=<slot> rauc.slot=<A|B>` with the kernel command line of the
slot (`/boot/kernel.cfg`). Without a readable grubenv it boots the slot last
confirmed (`known.env`), and `lux-health.service` writes a new grubenv with
that slot first.

The initrd (`image/initrd/`) is systemd with the modules of the storage
controllers, squashfs, ext4, overlayfs and the watchdogs. It mounts the slot,
then the boot and data partitions of the same disk and `/etc`, and makes the
machine ID on the first boot.

### Updates

RAUC writes a signed bundle (verity format) into the other slot; its
configuration (`/run/rauc/system.conf`, written at boot) names the slots of the
booted disk by PARTUUID. A slot written by an update is on trial until
`lux-health.service` confirms it (`rauc status mark-good`) once Docker answers
and the checks in `/usr/lib/lux/health.d` pass: a trial boot that is not
healthy within 15 minutes restarts the machine, and the hardware watchdog
(`RuntimeWatchdogSec=30s`) restarts a hung one, so that GRUB goes back to the
previous slot after three tries.

## Build

Requirements: Docker with linux/amd64 emulation.

```sh
build/make-dev-keys.sh                      # once: development CA and signing key in keys/, outside git
build/build-image.sh <output dir>
build/build-bundle.sh <output dir>/luxos-slot.raw <bundle.raucb> <version>
```

The build runs in the `luxos-build` container and keeps its caches in the
`luxos-build-cache` Docker volume. It builds the initrd, then the system with
the initrd and the CA certificate of the bundles (`$LUXOS_KEYS/ca.cert.pem`,
`keys/` by default). The output directory receives the slot image
`luxos-slot.raw` with its `luxos-slot.raw.sha256`, the `grub.cfg` of the boot
partition and the package manifest: what the installation stick carries.
`build-bundle.sh` signs the bundle with `$LUXOS_KEYS/signing.cert.pem` and
`signing.key.pem`.

## Test

```sh
build/build-image.sh <output dir> --extra-tree=/src/test/image-overlay --kernel-command-line=console=ttyS0,115200
test/install/run.sh <output dir> <work dir>/disk.raw 12G
test/qemu/run.sh <work dir>/disk.raw bios <work dir>/system-bios
test/qemu/run.sh <work dir>/disk.raw uefi <work dir>/system-uefi
test/qemu/make-test-bundles.sh <output dir> <work dir>
test/qemu/run.sh <work dir>/disk.raw bios <work dir>/update-bios update <work dir>/bundles.img
test/qemu/run.sh <work dir>/disk.raw uefi <work dir>/update-uefi update <work dir>/bundles.img
```

The test overlay adds a root autologin on the serial console.
`test/install/run.sh` installs the slot on a disk image with the installer of
the stick, on a loop device of a privileged container. The system test boots
the disk in QEMU with SeaBIOS or OVMF and checks the read-only root, transient
and persistent storage across a reboot, Docker, ZFS, the NVIDIA stack and ALSA.
The update test installs bundles from slot A to B and checks the fallback to A
after an update that is never healthy, one whose kernel hangs and a power cut
while a slot is written, the boot without grubenv, and that the machine ID, the
hostname and the changes to `/etc` persist across reboots and slots.
