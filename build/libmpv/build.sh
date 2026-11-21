#!/usr/bin/env bash
# Builds Matinee's libmpv-2.dll from shinchiro's mpv-winbuild-cmake recipe, with our patches and our pins, and collects
# the exact source of everything built into it. The same script runs in WSL (trial builds) and in the libmpv workflow
# (the build that gets published). See build/libmpv/README.md.
#
#   build.sh pin   --work DIR               Clone the recipe at RECIPE_COMMIT, apply our patches, resolve every source to
#                                           an exact commit/hash and write build/libmpv/pins.json. Run when bumping libmpv.
#   build.sh build --work DIR --out DIR     Build from pins.json only. Writes OUT/libmpv-<date>-x86_64.7z and OUT/source/.
#
# The work dir keeps the cross toolchain, the sources and ccache between runs, so a second build only redoes what
# changed. It must be on a Linux filesystem: under /mnt/<drive> (WSL's view of Windows drives) the build is very slow
# and case-insensitive.
set -euo pipefail

# The recipe commit `pin` uses (shinchiro master, 2026-11-09). `build` uses the commit recorded in pins.json.
RECIPE_COMMIT=7e36e1eab5094a642c5a3c1771551f06b5ec3224
# Every branch the recipe follows is pinned to its commit at this time, not to today's head: shinchiro built (and we
# tested) the 20261111 release from this recipe on that day, so those revisions are known to build together.
RECIPE_AS_OF=2026-11-11T00:00:00+00:00
RECIPE_REPO=https://github.com/shinchiro/mpv-winbuild-cmake
TARGET_ARCH=x86_64-w64-mingw32
GCC_ARCH=x86-64 # baseline x86-64, like the shinchiro build we replace (no AVX2 requirement)

REPO=$(cd "$(dirname "$0")/../.." && pwd)
PINS=$REPO/build/libmpv/pins.json
PATCHES=$REPO/build/libmpv/patches

usage() { sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

mode=${1:-}
[ -n "$mode" ] || usage
shift
WORK= OUT=
while [ $# -gt 0 ]; do
    case $1 in
        --work) WORK=$2; shift 2 ;;
        --out) OUT=$2; shift 2 ;;
        *) usage ;;
    esac
done
[ -n "$WORK" ] || usage
WORK=$(realpath -m "$WORK")
case $WORK in
    /mnt/*) echo "build.sh: --work $WORK is on a Windows drive; use a Linux path such as ~/matinee-libmpv" >&2; exit 2 ;;
esac
mkdir -p "$WORK"

log() { printf '\n== %s ==\n' "$*"; }

# Network steps get three tries: one dropped connection should not end a multi-hour run.
retry() { local i; for i in 1 2 3; do "$@" && return 0; sleep $((i * 10)); done; return 1; }

# Puts every fetched git source whose recipe patch step isn't done (an interrupted or failed run) back on exactly its
# pinned commit, so the patch step applies the recipe's patches once, to the pin. Its HEAD stamp is set to the pin too,
# which is what the recipe's reset_head.sh compares against.
settle_sources() {
    local dir name commit stamps
    [ -d "$WORK/src" ] || return 0
    for dir in "$WORK"/src/*/; do
        name=$(basename "$dir")
        [ -d "$dir/.git" ] || continue
        commit=$(jq -r --arg n "$name" '.packages[$n].commit // empty' "$PINS")
        stamps=$WORK/build/packages/$name-prefix/src/$name-stamp
        [ -n "$commit" ] && [ -d "$stamps" ] || continue
        [ -f "$stamps/$name-patch" ] && continue
        git -C "$dir" am --abort 2> /dev/null || true
        git -C "$dir" reset -q --hard "$commit"
        git -C "$dir" clean -q -fdx
        echo "$commit" > "$stamps/HEAD"
        echo "reset $name to its pin"
    done
}

# ninja for one target, up to three times: it resumes where it stopped. Each try first settles the sources, since what
# fails in practice is a dropped clone or a recipe patch step (git am) on a fresh partial clone, which then works from a
# clean pin.
build_target() {
    local i
    for i in 1 2 3; do
        settle_sources
        ninja -C "$WORK/build" "$1" && return 0
        echo "build.sh: ninja $1 failed (try $i of 3)"
        sleep $((i * 10))
    done
    return 1
}

# The build tool runs from a copy, so its obj/ and bin/ never mix with a Windows checkout's (the repo may be /mnt/d/...).
tool() {
    local copy=$WORK/tool
    local project
    rm -rf "$copy"
    mkdir -p "$copy/build" "$copy/src"
    cp "$REPO/global.json" "$REPO/Directory.Build.props" "$REPO/Matinee.slnx" "$copy/"
    cp -r "$REPO/build/Matinee.Build" "$copy/build/"
    cp -r "$REPO/src/Matinee.Update" "$copy/src/" # the one project the build tool references
    cp "$REPO/build/release-signing.pub.pem" "$copy/build/" # embedded by Matinee.Update
    for project in "$copy/build/Matinee.Build" "$copy/src/Matinee.Update"; do rm -rf "$project/bin" "$project/obj"; done
    dotnet run --project "$copy/build/Matinee.Build" -c Release -- "$@"
}

# A clean recipe checkout at $1 with our patches applied, in $WORK/recipe.
recipe() {
    local commit=$1 dir=$WORK/recipe
    if [ ! -d "$dir/.git" ]; then retry git clone -q --filter=blob:none "$RECIPE_REPO" "$dir"; fi
    retry git -C "$dir" fetch -q origin
    git -C "$dir" checkout -q -f "$commit"
    git -C "$dir" clean -q -fdx
    for patch in "$PATCHES"/*.patch; do
        [ -e "$patch" ] || continue
        log "patch $(basename "$patch")"
        git -C "$dir" apply --index "$patch"
    done
}

case $mode in
    pin)
        log "recipe $RECIPE_COMMIT"
        recipe "$RECIPE_COMMIT"
        log "pin"
        tool libmpv-pin --recipe "$WORK/recipe" --recipe-commit "$RECIPE_COMMIT" --as-of "$RECIPE_AS_OF" --out "$PINS"
        ;;
    build)
        [ -n "$OUT" ] || usage
        OUT=$(realpath -m "$OUT")
        commit=$(jq -r .recipe.commit "$PINS")
        log "recipe $commit"
        recipe "$commit"
        tool libmpv-apply-pins --recipe "$WORK/recipe" --recipe-commit "$commit" --pins "$PINS"

        log "python tools"
        if [ ! -x "$WORK/venv/bin/meson" ] || ! cmp -s "$REPO/build/libmpv/requirements.txt" "$WORK/venv/requirements.txt"; then
            rm -rf "$WORK/venv"
            python3 -m venv "$WORK/venv"
            "$WORK/venv/bin/pip" install -q -r "$REPO/build/libmpv/requirements.txt"
            cp "$REPO/build/libmpv/requirements.txt" "$WORK/venv/requirements.txt"
        fi
        export PATH=$WORK/venv/bin:$PATH

        log "configure"
        cmake -DTARGET_ARCH=$TARGET_ARCH -DGCC_ARCH=$GCC_ARCH -DSINGLE_SOURCE_LOCATION="$WORK/src" \
            -DRUSTUP_LOCATION="$WORK/rustup-unused" -G Ninja -B "$WORK/build" -S "$WORK/recipe"

        start=$(date +%s)
        log "toolchain"
        build_target gcc
        log "mpv"
        build_target mpv
        log "built in $(( ($(date +%s) - start) / 60 )) minutes"

        dev=$(find "$WORK/build" -maxdepth 1 -type d -name "mpv-dev-*" -printf '%T@ %p\n' | sort -n | tail -1 | cut -d' ' -f2-)
        [ -n "$dev" ] && [ -f "$dev/libmpv-2.dll" ] || { echo "build.sh: no mpv-dev folder with libmpv-2.dll in $WORK/build" >&2; exit 1; }
        rm -rf "$OUT"
        mkdir -p "$OUT"
        archive=$OUT/libmpv-$(date -u +%Y%m%d)-x86_64.7z
        log "pack $(basename "$archive")"
        (cd "$dev" && 7z a -bd -mx=9 "$archive" libmpv-2.dll include libmpv.dll.a > /dev/null)
        log "sources"
        tool libmpv-sources --sources "$WORK/src" --build "$WORK/build" --recipe "$WORK/recipe" --out "$OUT/source" \
            --pins "$PINS" --patches "$PATCHES"
        ls -l "$dev/libmpv-2.dll" "$archive"
        du -sh "$OUT/source"
        ;;
    *) usage ;;
esac
