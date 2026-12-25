#!/bin/bash
# Makes the signed RAUC bundle, in the verity format, that installs a system slot image built by build-image.sh or, with
# the image of its boot partition, one for the Raspberry Pi built by build-rpi.sh. The signing certificate and key are
# $LUXOS_KEYS/signing.cert.pem and signing.key.pem (keys/ of the repository by default).
# Usage: build/build-bundle.sh <slot image> <bundle> <version> [<boot image>]
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
slot=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
bundle=$(mkdir -p "$(dirname "$2")" && cd "$(dirname "$2")" && pwd)/$(basename "$2")
keys=$(cd "${LUXOS_KEYS:-$repo/keys}" && pwd)

compatible=luxos-x86-64
boot=()
if [[ -n ${4:-} ]]; then
  compatible=luxos-rpi-arm64
  boot=(-v "$(cd "$(dirname "$4")" && pwd)/$(basename "$4"):/boot.img:ro" -v "$repo/rpi/bundle-hook:/bundle-hook:ro")
fi

docker build -q -t luxos-build "$repo/build" >/dev/null
rm -f "$bundle"
docker run --rm \
  -v "$slot:/slot.raw:ro" \
  -v "$keys:/keys:ro" \
  -v "$(dirname "$bundle"):/output" \
  ${boot[@]+"${boot[@]}"} \
  -e COMPATIBLE="$compatible" -e VERSION="$3" -e BUNDLE="$(basename "$bundle")" \
  --entrypoint bash luxos-build -c '
    set -euo pipefail
    content=$(mktemp -d)
    cp /slot.raw "$content/system.img"
    cat >"$content/manifest.raucm" <<MANIFEST
[update]
compatible=$COMPATIBLE
version=$VERSION

[bundle]
format=verity

[image.system]
filename=system.img
MANIFEST
    if [[ -e /boot.img ]]; then
      cp /boot.img "$content/boot.img"
      cp /bundle-hook "$content/hook"
      cat >>"$content/manifest.raucm" <<MANIFEST

[hooks]
filename=hook

[image.boot]
filename=boot.img
hooks=post-install
MANIFEST
    fi
    rauc bundle --cert=/keys/signing.cert.pem --key=/keys/signing.key.pem "$content" "/output/$BUNDLE"
    cat >"$content/system.conf" <<CONF
[system]
compatible=$COMPATIBLE
bootloader=noop

[keyring]
path=/keys/ca.cert.pem
check-purpose=codesign
CONF
    rauc info --conf="$content/system.conf" "/output/$BUNDLE"'
