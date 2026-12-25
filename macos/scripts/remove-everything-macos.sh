#!/bin/bash
# FOR TESTING ONLY. Removes Clearlock from this Mac with its settings, permission and lid helper, as
# if it had never been installed. To just uninstall it, move it to the Trash.
#
#   curl -fsSL https://raw.githubusercontent.com/farhan2077/clearlock/main/macos/scripts/remove-everything-macos.sh | bash
#
# It leaves Clearlock Dev alone. For testing the script itself: CLEARLOCK_YES skips the question,
# CLEARLOCK_DRY_RUN only lists what it would do, CLEARLOCK_INSTALL_DIR and CLEARLOCK_ID point it elsewhere.
set -euo pipefail

die() { echo "Clearlock wasn't removed: $*" >&2; exit 1; }

# Shows a command in a dry run, runs it otherwise.
act() { if [[ -n ${CLEARLOCK_DRY_RUN:-} ]]; then echo "would run: $*"; else "$@"; fi; }

remove() { if [[ -e $1 ]]; then act rm -rf "$1"; [[ -n ${CLEARLOCK_DRY_RUN:-} ]] || echo "Removed $1"; fi; }

main() {
  local id="${CLEARLOCK_ID:-com.farhan2077.clearlock}" app="${CLEARLOCK_INSTALL_DIR:-/Applications}/Clearlock.app"
  local helper=/etc/sudoers.d/clearlock answer place

  [[ $(uname) == Darwin ]] || die "this one is for the Mac."
  [[ $EUID != 0 ]] || die "run it without sudo. It asks for your password if it needs to."
  if [[ -z ${CLEARLOCK_YES:-}${CLEARLOCK_DRY_RUN:-} ]]; then
    echo "This removes Clearlock, its settings and its Accessibility permission. It is meant for testing."
    # The script itself may be coming in on standard input, so ask the terminal.
    read -r -p "Continue? (y/N) " answer < /dev/tty || die "there's no terminal to ask in."
    [[ $answer == [yY]* ]] || { echo "Nothing was removed."; exit 0; }
  fi

  # Only the copy being removed, never Clearlock Dev or a build from the project folder.
  if pgrep -f "^$app/Contents/MacOS/" >/dev/null; then
    act pkill -f "^$app/Contents/MacOS/"
    sleep 1
  fi

  # The lid helper first: it needs the administrator password, and nothing is lost if that's refused.
  if [[ -e $helper && $id == com.farhan2077.clearlock ]]; then
    echo "The lid-closed helper needs your administrator password to be removed."
    act sudo pmset -a disablesleep 0 < /dev/tty
    act sudo rm "$helper" < /dev/tty
    [[ -n ${CLEARLOCK_DRY_RUN:-} ]] || echo "Removed $helper"
  fi

  # Before the app itself: macOS finds the permission by the app.
  act tccutil reset Accessibility "$id" 2>/dev/null || true
  remove "$app"
  act defaults delete "$id" 2>/dev/null || true
  [[ $id != com.farhan2077.clearlock ]] || remove "$HOME/.config/clearlock"
  for place in "Preferences/$id.plist" "Caches/$id" "HTTPStorages/$id" "HTTPStorages/$id.binarycookies" "Saved Application State/$id.savedState"; do
    remove "$HOME/Library/$place"
  done
  [[ -n ${CLEARLOCK_DRY_RUN:-} ]] && echo "Dry run: nothing was removed." || echo "Clearlock is gone."
}

main "$@"
