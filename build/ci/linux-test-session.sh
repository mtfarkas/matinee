#!/usr/bin/env bash
# Runs a command the way a Linux desktop session would: a private D-Bus session bus with an unlocked GNOME Keyring
# (Secret Service). Used by CI and for local Linux test runs (CONTRIBUTING.md). The keyring password is exported so
# a test that locks the keyring can unlock it again.
set -euo pipefail
export MATINEE_TEST_KEYRING_PASSWORD=matinee
# No display: keyring prompts must never reach a desktop (WSLg would show them on Windows); headless, they fail fast.
unset DISPLAY WAYLAND_DISPLAY
exec dbus-run-session -- bash -c 'printf %s "$MATINEE_TEST_KEYRING_PASSWORD" | gnome-keyring-daemon --unlock --components=secrets >/dev/null; exec "$@"' _ "$@"
