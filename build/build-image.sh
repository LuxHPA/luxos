#!/bin/bash
# Builds the Lux OS system slot in the luxos-build container: the image of the panel, the initrd, then the system with
# the initrd, the panel and the CA certificate that verifies the update bundles, $LUXOS_KEYS/ca.cert.pem (keys/ of the
# repository by default). $LUXOS_VERSION, N.N.N, is the version of the system and of its panel; without it the system
# has no version and the panel the one of its project. The library repositories luxdesign and luxapi are cloned next
# to this one. $LUXOS_CACHE is explained in common.sh.
# Usage: build/build-image.sh <output dir> [extra mkosi arguments of the system...]
set -euo pipefail

. "$(dirname "$0")/common.sh"
output=$(mkdir -p "$1" && cd "$1" && pwd)
shift

[[ -z ${LUXOS_VERSION:-} ]] || check_version "$LUXOS_VERSION"

# The image of the panel, built from this repository and the libraries next to it, goes into the slot as an archive
# that the first boot loads into Docker
panel_version=${LUXOS_VERSION:-$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$repo/panel/Directory.Build.props")}
panel_image=ghcr.io/luxhpa/luxos-panel:$panel_version
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/context/luxos" "$work/panel/usr/lib/lux/panel"
for source in "$repo/panel" "$repo/installer" "$repo/../luxapi" "$repo/../luxdesign"; do
  target=$work/context/$(basename "$source")
  [[ $source == "$repo/../"* ]] || target=$work/context/luxos/$(basename "$source")
  rsync -a --exclude bin --exclude obj --exclude .git --exclude .dev --exclude .DS_Store "$source/" "$target/"
done
docker build --platform linux/amd64 --build-arg VERSION="$panel_version" -f "$work/context/luxos/panel/Dockerfile" \
  -t "$panel_image" "$work/context"
docker save --output "$work/panel/usr/lib/lux/panel/luxos-panel.tar" "$panel_image"
echo "$panel_image" >"$work/panel/usr/lib/lux/panel/image"

prepare_container build initrd
build_stage image ""

container+=(-v "$output:/output" -v "$work/panel:/panel:ro")
mkosi_build image /output incremental \
  --build-directory="$cache/build" \
  --extra-tree="$cache/stage:/" \
  --extra-tree=/panel:/ \
  ${LUXOS_VERSION:+--image-version="$LUXOS_VERSION"} \
  "$@"

# The disk image of mkosi holds the slot alone, which the output already has
rm -f "$output/$(readlink "$output/luxos")" "$output/luxos"
