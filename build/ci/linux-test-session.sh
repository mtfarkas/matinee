#!/usr/bin/env bash
# Runs a command the way a Linux desktop session would: a private D-Bus session bus with an unlocked GNOME Keyring
# (Secret Service). Used by CI and for local Linux test runs (CONTRIBUTING.md).
# Everything the keyring keeps (its files, its control socket) lives in a temporary folder deleted afterwards, never
# in the user's real ~/.local/share/keyrings or $XDG_RUNTIME_DIR. The keyring password is exported so a test that
# locks the keyring can unlock it again.
set -euo pipefail
export MATINEE_TEST_KEYRING_PASSWORD=matinee
# No display: keyring prompts must never reach a desktop (WSLg would show them on Windows); headless, they fail fast.
unset DISPLAY WAYLAND_DISPLAY
session=$(mktemp -d)
trap 'rm -rf "$session"' EXIT
export XDG_DATA_HOME="$session/data" XDG_CONFIG_HOME="$session/config" XDG_RUNTIME_DIR="$session/run"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_RUNTIME_DIR"
chmod 700 "$XDG_RUNTIME_DIR"
dbus-run-session -- bash -c 'printf %s "$MATINEE_TEST_KEYRING_PASSWORD" | gnome-keyring-daemon --unlock --components=secrets >/dev/null; "$@"' _ "$@"
