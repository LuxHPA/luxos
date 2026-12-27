# Lux OS

The appliance operating system of [Lux High Precision Audio](https://luxhpa.github.io): a Debian 13 system for
64-bit PCs and for the 64-bit Raspberry Pi (3, 4, 5 and Zero 2 W) that runs LuxDSP, LuxPlayer, LuxController and a
media server, managed from a browser.

To download, install and use Lux OS, see the [user guide](https://luxhpa.github.io/luxos/overview/).

## Content

| Path | Content |
|---|---|
| `common/` | What the two system images share |
| `image/` | The system image for PCs, built with [mkosi](https://github.com/systemd/mkosi) |
| `rpi/` | The system image for the Raspberry Pi |
| `panel/` | LuxAdmin, the web interface of the appliance |
| `console/` | The screen of the PC and of the Raspberry Pi, the recovery menu, SSH and the firewall ([README](console/README.md)) |
| `stick/` | The live system of the installation stick |
| `installer/` | The installation page of the stick, with the libraries LuxAdmin and the image for the Raspberry Pi share with it |
| `build/` | The build scripts |
| `test/` | The installation, boot and update tests in QEMU |

## How it works

- The system is a read-only image in one of two slots, A and B. [RAUC](https://rauc.io) writes a signed update into
  the other slot; on a PC, GRUB goes back to the previous one when the new one fails to start three times.
- Settings and containers are on a separate data partition, which updates leave alone.
- LuxAdmin, LuxDSP, LuxController, LMS, Roon Server (on PCs) and the web server run in Docker containers, LuxPlayer as a
  systemd service.

## Raspberry Pi

- The card holds a partition with `autoboot.txt` and `network.txt`, which computers show as the drive `LUXOS`, a boot
  partition and a system partition for each slot, and the data partition, which grows to the end of the card at the first
  start.
- An update starts the other slot once, with the `tryboot` of the firmware. When its checks pass, `autoboot.txt` names it
  as the slot to start; with any other restart the firmware goes back to the confirmed one.
- `network.txt`, made from `network.txt.example` on the same partition, sets the network. The system reads it at every
  start and applies it when it changed.
- The sound card chosen in LuxAdmin is kept in `config.txt`, and the updates carry it over.

## Build

The build needs Docker with `linux/amd64` support, and `luxdesign` and `luxapi` cloned next to this repository.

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

The QEMU tests of the PC need an image built with a serial console:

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

With `bios` in place of `uefi` they start the PC from the BIOS.

The one of the Raspberry Pi takes the image of the card as it is, and starts its system on a virtual arm64 machine with
the kernel of Debian, without the firmware of the board:

```sh
test/qemu/run.sh out/luxos-rpi.img.xz rpi work/rpi
```

## License

GPL-3.0-or-later, see [LICENSE](LICENSE). The Geist fonts are under the SIL Open Font License 1.1 and the Lucide
icons under the ISC License. The packages in the image, such as the Linux kernel, OpenZFS and the NVIDIA driver, keep
their own licenses, in `/usr/share/doc` of the installed system.
