# The Lux OS panel for linux/amd64 and linux/arm64, built from this repository and the library repositories cloned next
# to it. Build from the folder that holds the clones:
#   docker build --platform linux/amd64,linux/arm64 --build-arg VERSION=<version> -f luxos/panel/Dockerfile -t ghcr.io/luxhpa/luxos-panel .
#
# The panel drives the host it runs on: the Docker Engine through its socket, systemd, NetworkManager, hostnamed and
# timedated through the system bus, and the commands of the host (lsblk, zpool, mount, smbpasswd, useradd) through
# nsenter into the mount, UTS, IPC, network and PID namespaces of its init. It runs as the container luxos-panel:
#   docker run -d --name luxos-panel --restart unless-stopped --privileged --pid host --network host \
#     -v /var/run/docker.sock:/var/run/docker.sock \
#     -v /run/dbus:/run/dbus \
#     -v /var/lib/lux:/var/lib/lux \
#     -v /srv/music:/srv/music:rslave \
#     ghcr.io/luxhpa/luxos-panel
# The host network gives it port 80 and the addresses of the appliance, the host PID namespace gives it the /proc of
# the host, for its statistics and for nsenter, and the privileges give it /sys, the disks and the namespaces of init.

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build

ARG VERSION=0.1.0
ARG TARGETARCH

WORKDIR /src
COPY luxos/panel luxos/panel
COPY luxos/installer luxos/installer
COPY luxapi luxapi
COPY luxdesign luxdesign

# The program goes in /out and the licenses of what it carries in /doc.
RUN bash luxdesign/packaging/container.sh luxos/panel /src "$TARGETARCH" "$VERSION"

FROM debian:13-slim

ARG VERSION=0.1.0

LABEL org.opencontainers.image.title="Lux OS panel" \
      org.opencontainers.image.licenses="GPL-3.0-or-later" \
      org.opencontainers.image.version="${VERSION}"

# The self-contained .NET server needs OpenSSL, the CA certificates, with which it reads the releases of the services,
# and ICU, with which it formats the pages in English and Italian. lspci and its database name the graphics cards;
# nsenter comes with util-linux, which every Debian image has.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libssl3t64 libicu76 ca-certificates pciutils \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /out/ /opt/luxos-panel/
COPY --from=build /doc/ /usr/share/doc/luxos-panel/

ENV DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp \
    ASPNETCORE_ENVIRONMENT=Production

EXPOSE 80
WORKDIR /opt/luxos-panel
ENTRYPOINT ["/opt/luxos-panel/luxos-panel"]
