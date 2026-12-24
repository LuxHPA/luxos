# Lux OS

Lux OS is the appliance operating system of the Lux High Precision Audio suite:
a closed Debian 13 (trixie) system for amd64 PCs that runs LuxDSP, LuxPlayer and
a media server, managed from its panel at `http://<name>.local`.

## Layout

| Path | Content |
|---|---|
| `image/` | mkosi project of the system image |
| `console/` | Boot splash, screen, recovery menu, support SSH and LAN firewall of the console ([README](console/README.md)) |
| `panel/` | Panel of the appliance, in a container |
| `stick/` | mkosi projects of the live system of the installation stick and of its initrd |
| `installer/` | Installation page of the stick |
| `build/` | Toolchain container, build, release and signing scripts |
| `test/install/` | Installation of the system on a disk image with the installer |
| `test/qemu/` | QEMU boot and update tests of the installed system and of the stick |

## System image

The image is built with [mkosi](https://github.com/systemd/mkosi) from a pinned
snapshot of snapshot.debian.org, plus the Docker and NVIDIA Debian repositories
(`image/mkosi.sandbox/etc/apt/sources.list.d/mkosi.sources`).

- Debian kernel 6.12 with `preempt=full` and every driver it has, except the
  families `image/mkosi.postinst` leaves out for the image and for the stick:
  TV, webcams, Bluetooth, touchscreens, industrial I/O, modems, InfiniBand,
  cluster file systems and the like. `image/mkosi.conf.d/70-firmware-devices.conf`
  lists the firmware of the network cards and of the storage controllers, for both
  as well.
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
  every boot by systemd-sysusers. ZFS imports the pools of
  `/etc/zfs/zpool.cache` whose disks are there, and a pool that does not open never
  fails the start; a pool found on other disks is imported only from the panel.
- Every Ethernet interface connects with DHCP through the profile of the image
  (`/usr/lib/NetworkManager/system-connections/lux-ethernet.nmconnection`), active on any number of interfaces at
  once; a profile of the installer or of the panel for an interface comes first.
- `/srv/music` is a shared mount point: disks and shares mounted under it
  appear in the containers that bind it with `rslave`. Each source is a mount in a
  folder of its own; the one of the system disk is `/srv/music/system-disk`, bound
  on itself.
- Samba shares `/run/lux/share`, a recursive bind of `/srv/music` whose top mount
  alone is read only (`run-lux-share.mount`, written by the panel): each source
  keeps its own access, while the root and the folder of a source that is not
  mounted refuse the writes.
- OpenSSH is installed and its own service disabled: the support access of the
  console (`luxos-ssh`) runs `lux-sshd.service` with its host keys in
  `/var/lib/lux/ssh`.
- The kernel command line has `quiet splash fbcon=font:TER16x32`: Plymouth shows
  the splash of the console after the initrd.
- `/etc/os-release` holds the version of the system in `IMAGE_VERSION`, which the
  panel reads; a development build without a version has none.

### Panel

`lux-panel.service` (`/usr/lib/lux/lux-panel`) starts the panel at every boot as
the container `luxos-panel`: privileged, on the host network (port 80) and in the
host PID namespace, with the Docker socket, `/run/dbus`, `/var/lib/lux` and
`/srv/music`. The slot carries the image of the panel
(`/usr/lib/lux/panel/luxos-panel.tar`, tagged as `/usr/lib/lux/panel/image`
names it, `ghcr.io/luxhpa/luxos-panel:<version>`), which the first boot loads
into Docker on the data partition and runs. From then on the container lives on:
Docker restarts it and the panel replaces it with its own updates. A slot whose
panel is newer than the one of the container, as after a system update, replaces
the container with its own at boot; an older one leaves the container as it is.
The health check of the slot waits for the panel to answer.

### LuxPlayer

The panel installs LuxPlayer in `/var/lib/lux/luxplayer`; `luxplayer.service`
starts it, as the user `luxplayer` with the `audio` group and real-time
priority, whenever it is installed. The ID of the player stays in
`/var/lib/lux/luxplayer-state`, on the data partition, outside the folder each
installation replaces.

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

The initrd (`image/initrd/`) is systemd with the modules of every storage
controller and hypervisor disk (`image/initrd/mkosi.conf.d/10-storage.conf`, which
the initrd of the stick includes), squashfs, ext4, overlayfs and the watchdogs. It mounts the slot,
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

## Installation stick

`luxos-<version>.iso` is a hybrid ISO image that boots with BIOS and UEFI,
written to a USB stick or burnt. GRUB (El Torito for BIOS and UEFI, an MBR for
BIOS and an EFI partition for UEFI on a stick) boots the live system: its initrd
(`stick/initrd/`) mounts the medium, found by the label `LUXOS`, on
`/run/luxos/medium`, and the squashfs of the live system (`stick/`), copied into
RAM, under a layer in RAM: the live system keeps running and restarts once the
stick is taken out after the installation. It has the drivers of the image but
sound and the graphics drivers that need firmware. The FAT partition `LUXOS-NET` holds
`network.txt.example`; the live system mounts it on `/run/luxos/stick`, turns
its `network.txt` into NetworkManager connections at every start
(`luxos-installer network`), shows the addresses of the installation page or the
mistake of `network.txt` on the screen, and serves the page on port 80 as
`lux.local`. The page installs the slot image and the `grub.cfg` of the medium.

## Build

Requirements: Docker with linux/amd64 emulation, and the repositories
`luxdesign` and `luxapi` cloned next to this one.

```sh
build/make-dev-keys.sh                      # once: development CA and signing key in keys/, outside git
build/build-image.sh <output dir>
build/build-iso.sh <output dir> <stick.iso>
build/build-bundle.sh <output dir>/luxos-slot.raw <bundle.raucb> <version>
build/build-release.sh <version> <output dir>
```

The build runs in the `luxos-build` container and keeps its caches in the
`luxos-build-cache` Docker volume; `$LUXOS_CACHE` names a folder of the volume
that keeps the work and the caches of a checkout apart from the others (the
downloaded packages stay shared). `build-image.sh` builds the image of the panel
with Docker, the initrd, then the system with the initrd, the panel and the CA
certificate of the bundles (`$LUXOS_KEYS/ca.cert.pem`, `keys/` by default), with
the version `$LUXOS_VERSION` when it is set. The output directory receives the
slot image `luxos-slot.raw` with its `luxos-slot.raw.sha256`, the `grub.cfg` of
the boot partition and the package manifest: what the installation stick
carries. `build-iso.sh` builds the installation page, the live system and its
initrd, and the stick with the slot of an output directory.
`build-release.sh` builds both with the version, leaving `luxos-slot.raw` and
`luxos-<version>.iso` in the output directory with the CA certificate alone;
`build-bundle.sh` signs the bundle with `$LUXOS_KEYS/signing.cert.pem` and
`signing.key.pem`.

## Test

```sh
LUXOS_VERSION=0.9.0 build/build-image.sh <output dir> --extra-tree=/src/test/image-overlay \
  --kernel-command-line=console=ttyS0,115200 --kernel-command-line=loglevel=6
build/build-iso.sh <output dir> <work dir>/stick.iso --extra-tree=/src/test/image-overlay \
  --kernel-command-line=console=ttyS0,115200 --kernel-command-line=loglevel=6
test/qemu/run.sh <work dir>/stick.iso bios <work dir>/stick-bios stick
test/qemu/run.sh <work dir>/stick.iso uefi <work dir>/stick-uefi stick
test/install/run.sh <output dir> <work dir>/disk.raw 12G
test/qemu/run.sh <work dir>/disk.raw bios <work dir>/system-bios
test/qemu/run.sh <work dir>/disk.raw uefi <work dir>/system-uefi
test/qemu/make-test-bundles.sh <output dir> <work dir>
test/qemu/run.sh <work dir>/disk.raw bios <work dir>/update-bios update <work dir>/bundles.img
test/qemu/run.sh <work dir>/disk.raw uefi <work dir>/update-uefi update <work dir>/bundles.img
```

The test overlay adds a root autologin on the serial console, and the test
command line the kernel messages the tests wait for.
`test/install/run.sh` installs the slot on a disk image with the installer of
the stick, on a loop device of a privileged container. The system test boots
the disk in QEMU with SeaBIOS or OVMF and checks the read-only root, transient
and persistent storage across a reboot, Docker, ZFS, the NVIDIA stack, ALSA, the
version of the image, the panel with its setup wizard from the LAN, the screen
and the recovery menu of the console without a shell, the LAN firewall, the
support SSH on and off, and the ID of LuxPlayer across a reboot. The stick test
boots the ISO as a USB disk with a static address in `network.txt` and checks the
medium, the network, the screen and the installation page.
The update test installs bundles from slot A to B and checks the fallback to A
after an update that is never healthy, one whose kernel hangs and a power cut
while a slot is written, the boot without grubenv, and that the machine ID, the
hostname and the changes to `/etc` persist across reboots and slots.
