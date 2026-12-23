# QEMU x86-64 with SeaBIOS and OVMF for boot tests of Lux OS images, the tools that write network.txt on the stick and
# the browser that draws the pages of the panel and of the installer.
FROM debian:trixie

RUN apt-get update \
 && apt-get install -y --no-install-recommends \
      qemu-system-x86 \
      qemu-utils \
      ovmf \
      seabios \
      python3 \
      fdisk \
      mtools \
      chromium \
      python3-websocket \
 && rm -rf /var/lib/apt/lists/*
