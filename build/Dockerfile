# Toolchain for building the Lux OS system image with mkosi, its RAUC update bundles and the installation stick.
# The container runs natively; amd64 binaries of the image (maintainer scripts,
# DKMS builds, GRUB of the stick) run through the host's binfmt emulation.
FROM debian:trixie

RUN dpkg --add-architecture amd64 \
 && apt-get update \
 && apt-get install -y --no-install-recommends \
      mkosi \
      systemd \
      systemd-repart \
      apt \
      dpkg-dev \
      reprepro \
      debian-archive-keyring \
      ca-certificates \
      gnupg \
      curl \
      kmod \
      cpio \
      zstd \
      xz-utils \
      squashfs-tools \
      e2fsprogs \
      dosfstools \
      mtools \
      fdisk \
      python3 \
      rauc \
      openssl \
      xorriso \
      grub-common:amd64 \
      grub-pc-bin:amd64 \
      grub-efi-amd64-bin:amd64 \
 && rm -rf /var/lib/apt/lists/*

ENTRYPOINT ["mkosi"]
