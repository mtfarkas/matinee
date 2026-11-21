#!/usr/bin/env bash
# One-time setup of Ubuntu 24.04 (WSL, or the GitHub ubuntu-latest runner) for build/libmpv/build.sh.
# Installs the packages shinchiro's recipe lists for Ubuntu (minus the clang-only ones; we build with GCC) and, when
# dotnet is missing, the .NET SDK that global.json names. Python tools (meson, mako, ...) go into a venv that build.sh
# makes, at the versions in requirements.txt.
set -euo pipefail

SUDO=
if [ "$(id -u)" -ne 0 ]; then SUDO=sudo; fi
REPO=$(cd "$(dirname "$0")/../.." && pwd)

$SUDO apt-get update
$SUDO env DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    build-essential bison flex gettext git mercurial subversion ninja-build gyp cmake yasm nasm automake pkgconf \
    libtool libtool-bin gcc-multilib g++-multilib libgmp-dev libmpfr-dev libmpc-dev libgcrypt20-dev gperf ragel \
    texinfo autopoint re2c asciidoc python3-pip python3-venv docbook2x unzip p7zip-full curl ccache ca-certificates \
    xz-utils jq

# The recipe's scripts assume bash where they say sh.
$SUDO ln -sf /bin/bash /bin/sh

if ! command -v dotnet > /dev/null; then
    installer=$(mktemp)
    curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$installer"
    $SUDO bash "$installer" --jsonfile "$REPO/global.json" --install-dir /usr/share/dotnet
    $SUDO ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet
    rm -f "$installer"
fi
dotnet --version
