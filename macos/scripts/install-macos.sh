#!/bin/bash
# Installs the latest Clearlock release into /Applications and opens it.
#
#   curl -fsSL https://raw.githubusercontent.com/farhan2077/clearlock/main/macos/scripts/install-macos.sh | bash
#
# It never replaces an installed copy (Clearlock has its own updater), never asks for an administrator
# password, and only installs an app signed with Clearlock's own certificate. Accessibility still
# has to be allowed by hand; macOS doesn't let any script do that.
set -euo pipefail

REPO=https://github.com/farhan2077/clearlock
# The same check the in-app updater makes: Clearlock's bundle ID and signing certificate.
REQUIREMENT='identifier "com.farhan2077.clearlock" and certificate leaf = H"31ceb0136772b04d3564323ab22f56c98c1eb2a1"'

die() { echo "Clearlock wasn't installed: $*" >&2; exit 1; }

# Everything runs from here, so a download cut off halfway does nothing.
main() {
  local dest="${CLEARLOCK_INSTALL_DIR:-/Applications}" app version tag
  app="$dest/Clearlock.app"

  [[ $(uname) == Darwin ]] || die "it only runs on a Mac."
  (( $(sw_vers -productVersion | cut -d. -f1) >= 26 )) || die "it needs macOS 26 or later."
  if [[ -e $app ]]; then
    echo "Clearlock is already installed. To update it, choose Check for Updates… from its menu bar icon."
    exit 0
  fi
  [[ -d $dest && -w $dest ]] || die "you can't write to $dest. Use an administrator account, or the download at $REPO/releases/latest."

  # The latest release's address ends in its tag, like v1.0.0.
  tag=$(curl -fsSLI -o /dev/null -w '%{url_effective}' "$REPO/releases/latest") || die "GitHub couldn't be reached."
  tag=${tag##*/}
  [[ $tag =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "no release was found."
  version=${tag#v}

  tmp=$(mktemp -d)
  trap 'rm -rf "$tmp"' EXIT
  echo "Downloading Clearlock $version…"
  curl -fL --progress-bar -o "$tmp/Clearlock.zip" "$REPO/releases/download/$tag/Clearlock-$version.zip" || die "the download failed."
  ditto -x -k "$tmp/Clearlock.zip" "$tmp/app" || die "the download is damaged."
  codesign --verify --deep --strict -R="$REQUIREMENT" "$tmp/app/Clearlock.app" 2>/dev/null \
    || die "the download isn't signed by Clearlock's developer."

  ditto "$tmp/app/Clearlock.app" "$app" || die "it couldn't be copied to $dest."
  echo "Installed Clearlock $version in $dest."
  [[ -n ${CLEARLOCK_NO_OPEN:-} ]] || open "$app"
  echo "One step left: in the window that opens, choose Continue, then Allow…, and turn on Clearlock."
}

main "$@"
