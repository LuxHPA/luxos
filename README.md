# Lux OS

The appliance operating system of [Lux High Precision Audio](https://luxhpa.github.io). It is a Debian 13 system for
64-bit PCs and for the Raspberry Pi 3, 4, 5 and Zero 2 W. It runs LuxDSP, LuxPlayer, LuxController and a media server,
all managed from a web browser.

For downloads and instructions, see the [user guide](https://luxhpa.github.io/luxos/overview/).

## Contents

| Path | Contents |
|---|---|
| `common/` | Files shared by the two system images |
| `image/` | The system image for PCs, built with [mkosi](https://github.com/systemd/mkosi) |
| `rpi/` | The system image for the Raspberry Pi |
| `panel/` | LuxAdmin, the web interface of the appliance |
| `console/` | The appliance screen, the recovery menu, SSH and the firewall ([README](console/README.md)) |
| `stick/` | The live system of the installation stick |
| `installer/` | The installation page on the stick, and the libraries it shares with LuxAdmin and the Raspberry Pi image |
| `build/` | The build scripts |
| `test/` | The installation, boot and update tests in QEMU |

## How it works

- The system is a read-only image in one of two slots, A and B. [RAUC](https://rauc.io) writes a signed update into the
  other slot; on a PC, GRUB returns to the previous slot if the new one fails to start three times.
- Settings and containers are on a separate data partition.
- LuxAdmin, LuxDSP, LuxController, LMS, Roon Server (on PCs), Navidrome, Jellyfin, Plex Media Server and the web server
  run in Docker containers, LuxPlayer as a systemd service.

## Raspberry Pi

- The card has a partition with `autoboot.txt` and `network.txt`, which computers show as the `LUXOS` drive, a boot
  partition and a system partition for each slot, and a data partition, which expands to fill the card at the first
  start.
- After an update, the firmware starts the other slot once, using `tryboot`. If the checks pass, `autoboot.txt` is
  updated to make it the default slot. Otherwise, the next restart returns to the previous slot.
- `network.txt` configures the network. You create it from `network.txt.example` on the same partition. The system
  checks it at every start and applies any changes.
- The sound card selected in LuxAdmin is set in `config.txt`, and updates copy the setting to the new slot.

## Build

The build requires Docker with `linux/amd64` support. Clone `luxdesign` and `luxapi` next to this repository.

```sh
for repo in luxos luxdesign luxapi; do git clone https://github.com/LuxHPA/$repo.git; done
cd luxos
build/make-dev-keys.sh                 # once: development keys for the updates, in keys/
build/build-release.sh 0.1.0 out       # out/luxos.iso and out/luxos-slot.raw
build/build-bundle.sh out/luxos-slot.raw out/luxos-0.1.0.raucb 0.1.0
```

For the Raspberry Pi:

```sh
build/build-rpi.sh 0.1.0 out           # out/luxos-rpi.img.xz, for the card
build/build-bundle.sh out/luxos-rpi-system.img out/luxos-rpi-0.1.0.raucb 0.1.0 out/luxos-rpi-boot.img
```

## Test

```sh
dotnet test panel/LuxOs.Panel.slnx
dotnet test installer/LuxOs.Installer.slnx
```

The QEMU tests for the PC require an image built with a serial console:

```sh
serial="--extra-tree=/src/test/image-overlay --kernel-command-line=console=ttyS0,115200 --kernel-command-line=loglevel=6"
LUXOS_VERSION=0.9.0 build/build-image.sh out $serial
build/build-iso.sh out work/stick.iso $serial
test/qemu/run.sh work/stick.iso uefi work/stick stick              # the stick
test/install/run.sh out work/disk.raw 12G                          # installs on a disk image
test/qemu/run.sh work/disk.raw uefi work/system                    # the installed system
test/qemu/make-test-bundles.sh out work
test/qemu/run.sh work/disk.raw uefi work/update update work/bundles.img   # the updates
```

To test BIOS boot, replace `uefi` with `bios`.

The Raspberry Pi test uses the release image and boots its system in an arm64 virtual machine with the Debian kernel. It
does not test the board's firmware:

```sh
test/qemu/run.sh out/luxos-rpi.img.xz rpi work/rpi
```

## License

GPL-3.0-or-later, see [LICENSE](LICENSE). The Geist fonts are licensed under the SIL Open Font License 1.1 and the
Lucide icons under the ISC License. The packages in the image, such as the Linux kernel, OpenZFS and the NVIDIA driver,
have their own licenses, which are in `/usr/share/doc` on the installed system.
