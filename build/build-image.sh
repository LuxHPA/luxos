#!/bin/bash
# Builds the Lux OS system slot in the luxos-build container: the initrd, then the system with the initrd and the CA
# certificate that verifies the update bundles, $LUXOS_KEYS/ca.cert.pem (keys/ of the repository by default).
# Usage: build/build-image.sh <output dir> [extra mkosi arguments of the system...]
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
output=$(mkdir -p "$1" && cd "$1" && pwd)
keys=$(cd "${LUXOS_KEYS:-$repo/keys}" && pwd)
shift

docker build --platform linux/arm64 -t luxos-build "$repo/build"
docker volume create luxos-build-cache >/dev/null

container=(docker run --rm --privileged --platform linux/arm64 -v "$repo:/src:ro" -v luxos-build-cache:/cache)
mkosi=(
  --workspace-directory=/cache/workspace
  --cache-directory=/cache/incremental
  --package-cache-directory=/cache/packages
  --incremental=yes
  --force
)

"${container[@]}" --entrypoint mkdir luxos-build -p /cache/build /cache/initrd
"${container[@]}" luxos-build --directory=/src/image/initrd --output-directory=/cache/initrd "${mkosi[@]}" build

"${container[@]}" -v "$keys/ca.cert.pem:/keys/ca.cert.pem:ro" --entrypoint bash luxos-build -c '
  rm -rf /cache/stage
  mkdir -p /cache/stage/boot /cache/stage/usr/lib/lux/rauc
  cp /cache/initrd/initrd.cpio.zst /cache/stage/boot/initrd.img
  cp /keys/ca.cert.pem /cache/stage/usr/lib/lux/rauc/ca.cert.pem'

"${container[@]}" -v "$output:/output" luxos-build \
  --directory=/src/image \
  --output-directory=/output \
  --build-directory=/cache/build \
  --extra-tree=/cache/stage:/ \
  "${mkosi[@]}" \
  "$@" \
  build

# The disk image of mkosi holds the slot alone, which the output already has
rm -f "$output/$(readlink "$output/luxos")" "$output/luxos"
