# QEMU x86-64 with SeaBIOS and OVMF for boot tests of Lux OS images.
FROM debian:trixie

RUN apt-get update \
 && apt-get install -y --no-install-recommends \
      qemu-system-x86 \
      qemu-utils \
      ovmf \
      seabios \
      python3 \
 && rm -rf /var/lib/apt/lists/*
