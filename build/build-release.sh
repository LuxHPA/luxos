#!/bin/bash
# Builds a release of Lux OS: the system slot with the version written in it, and the installation stick that carries
# it, luxos-<version>.iso. Needs only the CA certificate of the bundles, $LUXOS_KEYS/ca.cert.pem; build-bundle.sh signs
# the update bundle of the same slot afterwards.
# Usage: build/build-release.sh <version> <output dir>
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
version=$1
output=$(mkdir -p "$2" && cd "$2" && pwd)

LUXOS_VERSION=$version "$repo/build/build-image.sh" "$output"
"$repo/build/build-iso.sh" "$output" "$output/luxos-$version.iso"
