#!/bin/bash
# Packages a Windows release on the Mac: takes the app GitHub built for the current commit, signs
# it with Clearlock's own key and checks it.
#
#   windows/scripts/release.sh 0.1.0                                 Dry run: into windows/build/release/
#   windows/scripts/release.sh 0.1.0 --publish --notes <file> [--preview]
#                                Also tags windows-v0.1.0 and creates the GitHub release.
#
# Publishing needs the owner's go-ahead for that version. Windows releases are never GitHub's
# "latest" and never carry a .zip: installed Mac copies update from the latest release's .zip.
set -euo pipefail

TOP=$(cd "$(dirname "$0")/../.." && pwd)
REPO=farhan2077/clearlock
OUT="$TOP/windows/build/release"
KEY="$TOP/.signing/windows-key.pem" CERT="$TOP/.signing/windows-cert.pem"
die() { echo "release: $*" >&2; exit 1; }

VERSION=${1:-}; shift || true
PUBLISH= NOTES= PREVIEW=
while (( $# )); do
  case $1 in
    --publish) PUBLISH=1 ;;
    --preview) PREVIEW=1 ;;
    --notes) NOTES=${2:-}; shift ;;
    *) die "unknown option $1" ;;
  esac
  shift
done

cd "$TOP"
[[ $VERSION =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || die "give a version like 0.1.0"
grep -q "<Version>$VERSION</Version>" windows/Directory.Build.props || die "windows/Directory.Build.props has another version"
[[ -f $KEY && -f $CERT ]] || die "no signing key; run windows/scripts/setup-signing.sh"
command -v osslsigncode >/dev/null || die "osslsigncode is missing (brew install osslsigncode)"
FINGERPRINT=$(openssl x509 -in "$CERT" -noout -fingerprint -sha256 | sed 's/.*=//; s/://g')
grep -q "$FINGERPRINT" windows/scripts/install-windows.ps1 || die "install-windows.ps1 doesn't trust this key"
git fetch --quiet --tags origin
[[ -z $(git tag -l "windows-v$VERSION") ]] || die "windows-v$VERSION is already tagged"
if [[ -n $PUBLISH ]]; then
  [[ -s $NOTES ]] || die "publishing needs --notes <file>"
  [[ -z $(git status --porcelain -- windows) ]] || die "windows/ has uncommitted changes"
fi

COMMIT=$(git rev-parse HEAD)
RUN=$(gh run list --repo $REPO --workflow windows-tests.yml --commit "$COMMIT" --status success --limit 1 --json databaseId --jq '.[0].databaseId // empty')
[[ -n $RUN ]] || die "GitHub has no successful Windows build of $COMMIT"

rm -rf "$OUT"; mkdir -p "$OUT/unsigned"
gh run download "$RUN" --repo $REPO --dir "$OUT/unsigned" --pattern 'Clearlock-*'
for arch in x64 arm64; do
  exe="$OUT/Clearlock-$VERSION-$arch.exe"
  osslsigncode sign -certs "$CERT" -key "$KEY" -h sha256 -n Clearlock -i "https://github.com/$REPO" \
    -in "$OUT/unsigned/Clearlock-$arch/Clearlock.exe" -out "$exe" >/dev/null
  osslsigncode verify -CAfile "$CERT" "$exe" >/dev/null || die "the signature on $exe doesn't verify"
  echo "$(basename "$exe"): $(( $(stat -f %z "$exe") / 1000 )) kB, SHA-256 $(shasum -a 256 "$exe" | cut -d' ' -f1)"
done
rm -r "$OUT/unsigned"

if [[ -z $PUBLISH ]]; then
  echo "Dry run: nothing was tagged or published. The files are in $OUT."
  exit 0
fi
git fetch --quiet origin main
git merge-base --is-ancestor "$COMMIT" origin/main || die "this commit isn't on GitHub's main"
gh release create "windows-v$VERSION" "$OUT"/Clearlock-"$VERSION"-{x64,arm64}.exe --repo $REPO --target "$COMMIT" \
  --title "Clearlock for Windows $VERSION" --notes-file "$NOTES" --latest=false ${PREVIEW:+--prerelease}
