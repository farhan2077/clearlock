#!/bin/bash
# Creates Clearlock's own Windows signing key in .signing/ (run on the Mac, once).
# The install script trusts only this key, and the updater will too. Keep .signing/ backed up:
# a new key means every installed copy refuses the next version.
set -euo pipefail

TOP=$(cd "$(dirname "$0")/../.." && pwd)
KEY="$TOP/.signing/windows-key.pem" CERT="$TOP/.signing/windows-cert.pem"

if [[ -e $KEY || -e $CERT ]]; then
  echo "The Windows signing key already exists in $TOP/.signing."
  exit 0
fi
mkdir -p "$TOP/.signing"
umask 077
openssl req -x509 -newkey rsa:3072 -nodes -days 7300 -sha256 -keyout "$KEY" -out "$CERT" \
  -subj "/CN=Clearlock Self-Signed (Windows)" \
  -addext "basicConstraints=critical,CA:false" \
  -addext "keyUsage=critical,digitalSignature" \
  -addext "extendedKeyUsage=critical,codeSigning" 2>/dev/null
echo "Created the Windows signing key in $TOP/.signing. Back that folder up now."
echo "SHA-256, for install-windows.ps1: $(openssl x509 -in "$CERT" -noout -fingerprint -sha256 | sed 's/.*=//; s/://g')"
