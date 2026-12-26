# QEMU for boot tests of Lux OS images, x86-64 with SeaBIOS and OVMF and arm64 with a kernel, the tools that write
# network.txt on the stick and the browser that draws the pages of the panel and of the installer.

# The kernels of the Raspberry Pi have no drivers for the disks and the network of a virtual machine: the one of Debian
# starts its system, with the modules as a disk for the system and as an archive that goes before its initrd
FROM --platform=linux/arm64 debian:trixie AS arm64

RUN apt-get update \
 && apt-get install -y --no-install-recommends linux-image-arm64 squashfs-tools cpio \
 && mkdir /arm64 \
 && cp /boot/vmlinuz-* /arm64/vmlinuz \
 && mksquashfs /usr/lib/modules /arm64/modules.img -quiet \
 && find usr/lib/modules | sed '1i usr\nusr/lib' | cpio -o -H newc --quiet >/arm64/modules.cpio

FROM debian:trixie

RUN apt-get update \
 && apt-get install -y --no-install-recommends \
      qemu-system-x86 \
      qemu-system-arm \
      qemu-utils \
      ovmf \
      seabios \
      python3 \
      fdisk \
      mtools \
      chromium \
      python3-websocket \
 && rm -rf /var/lib/apt/lists/*

COPY --from=arm64 /arm64 /arm64
