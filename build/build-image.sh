#!/bin/bash
# Builds the Lux OS system image in the luxos-build container.
# Usage: build/build-image.sh <output dir> [extra mkosi arguments...]
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
output=$(mkdir -p "$1" && cd "$1" && pwd)
shift

docker build --platform linux/arm64 -t luxos-build "$repo/build"
docker volume create luxos-build-cache >/dev/null
docker run --rm --platform linux/arm64 -v luxos-build-cache:/cache --entrypoint mkdir luxos-build -p /cache/build

docker run --rm --privileged --platform linux/arm64 \
  -v "$repo:/src:ro" \
  -v luxos-build-cache:/cache \
  -v "$output:/output" \
  luxos-build \
  --directory=/src/image \
  --workspace-directory=/cache/workspace \
  --cache-directory=/cache/incremental \
  --package-cache-directory=/cache/packages \
  --output-directory=/output \
  --build-directory=/cache/build \
  --incremental=yes \
  --force \
  "$@" \
  build
