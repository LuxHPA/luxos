# Lux OS

The appliance operating system of [Lux High Precision Audio](https://luxhpa.github.io): a Debian 13 system for
64-bit PCs that runs LuxDSP, LuxPlayer and a media server, managed from a browser.

To download, install and use Lux OS, see the [user guide](https://luxhpa.github.io/luxos/overview/).

## Content

| Path | Content |
|---|---|
| `image/` | The system image, built with [mkosi](https://github.com/systemd/mkosi) |
| `panel/` | Admin, the web interface of the appliance |
| `console/` | The screen of the PC, the recovery menu, SSH and the LAN firewall ([README](console/README.md)) |
| `stick/` | The live system of the installation stick |
| `installer/` | The installation page of the stick |
| `build/` | The build scripts |
| `test/` | The installation, boot and update tests in QEMU |

## How it works

- The system is a read-only image in one of two slots, A and B. [RAUC](https://rauc.io) writes a signed update into
  the other slot, and GRUB goes back to the previous one when the new one fails to start three times.
- Settings and containers are on a separate data partition, which updates leave alone.
- Admin, LuxDSP, LMS, Roon Server and the web server run in Docker containers, LuxPlayer as a systemd service.

## Build

The build needs Docker with `linux/amd64` support, and `luxdesign` and `luxapi` cloned next to this repository.

```sh
for repo in luxos luxdesign luxapi; do git clone https://github.com/LuxHPA/$repo.git; done
cd luxos
build/make-dev-keys.sh                 # once: development keys for the updates, in keys/
build/build-release.sh 0.1.0 out       # out/luxos.iso and out/luxos-slot.raw
build/build-bundle.sh out/luxos-slot.raw out/luxos-0.1.0.raucb 0.1.0
```

## Test

```sh
dotnet test panel/LuxOs.Panel.slnx
dotnet test installer/LuxOs.Installer.slnx
```

The QEMU tests need an image built with a serial console:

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

## License

GPL-3.0-or-later, see [LICENSE](LICENSE). The Geist fonts are under the SIL Open Font License 1.1 and the Lucide
icons under the ISC License. The packages in the image, such as the Linux kernel, OpenZFS and the NVIDIA driver, keep
their own licenses, in `/usr/share/doc` of the installed system.
