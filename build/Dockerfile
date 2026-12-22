# Toolchain for building the Lux OS system image with mkosi and its RAUC update bundles.
# The container runs natively; amd64 binaries of the image (maintainer scripts,
# DKMS builds) run through the host's binfmt emulation.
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
 && rm -rf /var/lib/apt/lists/*

ENTRYPOINT ["mkosi"]
