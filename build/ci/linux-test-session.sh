#!/usr/bin/env bash
# Runs a command the way a Linux desktop session would: a private D-Bus session bus with an unlocked GNOME Keyring
# (Secret Service). Used by CI and for local Linux test runs (CONTRIBUTING.md).
set -euo pipefail
exec dbus-run-session -- bash -c 'printf matinee | gnome-keyring-daemon --unlock --components=secrets >/dev/null; exec "$@"' _ "$@"
