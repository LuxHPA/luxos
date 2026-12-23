#!/bin/bash
# Builds the Lux OS system slot in the luxos-build container: the image of the panel, the initrd, then the system with
# the initrd, the panel and the CA certificate that verifies the update bundles, $LUXOS_KEYS/ca.cert.pem (keys/ of the
# repository by default). $LUXOS_VERSION, N.N.N, is the version of the system and of its panel; without it the system
# has no version and the panel the one of its project. The library repositories luxdesign and luxapi are cloned next
# to this one. $LUXOS_CACHE names a folder of the luxos-build-cache volume that keeps the work and the caches of this
# build apart from the builds of other checkouts; only the downloaded packages are shared.
# Usage: build/build-image.sh <output dir> [extra mkosi arguments of the system...]
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
output=$(mkdir -p "$1" && cd "$1" && pwd)
keys=$(cd "${LUXOS_KEYS:-$repo/keys}" && pwd)
shift
cache=/cache${LUXOS_CACHE:+/$LUXOS_CACHE}

if [[ -n ${LUXOS_VERSION:-} && ! $LUXOS_VERSION =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "LUXOS_VERSION is not N.N.N: $LUXOS_VERSION" >&2
  exit 2
fi

# The image of the panel, built from this repository and the libraries next to it, goes into the slot as an archive
# that the first boot loads into Docker
panel_version=${LUXOS_VERSION:-$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$repo/panel/Directory.Build.props")}
panel_image=ghcr.io/luxhpa/luxos-panel:$panel_version
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/context/luxos" "$work/panel/usr/lib/lux/panel"
for source in "$repo/panel" "$repo/../luxapi" "$repo/../luxdesign"; do
  target=$work/context/$(basename "$source")
  [[ $source == "$repo/panel" ]] && target=$work/context/luxos/panel
  rsync -a --exclude bin --exclude obj --exclude .git --exclude .dev --exclude .DS_Store "$source/" "$target/"
done
docker build --platform linux/amd64 --build-arg VERSION="$panel_version" -f "$work/context/luxos/panel/Dockerfile" \
  -t "$panel_image" "$work/context"
docker save --output "$work/panel/usr/lib/lux/panel/luxos-panel.tar" "$panel_image"
echo "$panel_image" >"$work/panel/usr/lib/lux/panel/image"

docker build --platform linux/arm64 -t luxos-build "$repo/build"
docker volume create luxos-build-cache >/dev/null

container=(docker run --rm --privileged --platform linux/arm64 -v "$repo:/src:ro" -v luxos-build-cache:/cache)
mkosi=(
  --workspace-directory="$cache/workspace"
  --package-cache-directory=/cache/packages
  --incremental=yes
  --force
)

"${container[@]}" --entrypoint mkdir luxos-build -p "$cache/build" "$cache/initrd" "$cache/workspace"
"${container[@]}" luxos-build --directory=/src/image/initrd --output-directory="$cache/initrd" \
  --cache-directory="$cache/incremental-initrd" "${mkosi[@]}" build

"${container[@]}" -v "$keys/ca.cert.pem:/keys/ca.cert.pem:ro" -e STAGE="$cache/stage" -e INITRD="$cache/initrd" \
  --entrypoint bash luxos-build -c '
  rm -rf "$STAGE"
  mkdir -p "$STAGE/boot" "$STAGE/usr/lib/lux/rauc"
  cp "$INITRD/initrd.cpio.zst" "$STAGE/boot/initrd.img"
  cp /keys/ca.cert.pem "$STAGE/usr/lib/lux/rauc/ca.cert.pem"'

"${container[@]}" -v "$output:/output" -v "$work/panel:/panel:ro" luxos-build \
  --directory=/src/image \
  --output-directory=/output \
  --build-directory="$cache/build" \
  --cache-directory="$cache/incremental" \
  --extra-tree="$cache/stage:/" \
  --extra-tree=/panel:/ \
  ${LUXOS_VERSION:+--image-version="$LUXOS_VERSION"} \
  "${mkosi[@]}" \
  "$@" \
  build

# The disk image of mkosi holds the slot alone, which the output already has
rm -f "$output/$(readlink "$output/luxos")" "$output/luxos"
