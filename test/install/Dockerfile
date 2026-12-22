# The tools the installer runs on the stick, for installing Lux OS on a loop disk; GRUB is the amd64 build, which runs
# through the host's binfmt emulation.
FROM debian:trixie

RUN dpkg --add-architecture amd64 \
 && apt-get update \
 && apt-get install -y --no-install-recommends \
      util-linux \
      fdisk \
      udev \
      e2fsprogs \
      dosfstools \
      squashfs-tools \
      libicu76 \
      grub-common:amd64 \
      grub2-common:amd64 \
      grub-pc-bin:amd64 \
      grub-efi-amd64-bin:amd64 \
 && rm -rf /var/lib/apt/lists/*
