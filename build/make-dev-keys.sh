#!/bin/bash
# Makes a development CA and signing key for the RAUC bundles in $LUXOS_KEYS (keys/ of the repository by default),
# outside git. Release builds take theirs from the release pipeline.
# Usage: build/make-dev-keys.sh
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
keys=${LUXOS_KEYS:-$repo/keys}
mkdir -p "$keys"
cd "$keys"

openssl req -x509 -newkey rsa:4096 -nodes -days 3650 -keyout ca.key.pem -out ca.cert.pem \
  -subj "/O=LuxHPA/CN=Lux OS development CA" \
  -addext basicConstraints=critical,CA:TRUE -addext keyUsage=critical,keyCertSign,cRLSign
openssl req -newkey rsa:4096 -nodes -keyout signing.key.pem -out signing.csr.pem \
  -subj "/O=LuxHPA/CN=Lux OS development bundles"
openssl x509 -req -days 3650 -in signing.csr.pem -CA ca.cert.pem -CAkey ca.key.pem -CAcreateserial -out signing.cert.pem \
  -extfile <(printf 'basicConstraints=CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=codeSigning\n')
rm signing.csr.pem ca.cert.srl
chmod 600 ca.key.pem signing.key.pem
