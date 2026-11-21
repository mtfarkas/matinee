# build/libmpv

How Matinee's libmpv is built, from pinned sources, and how to run a trial build in WSL: see
[CONTRIBUTING.md → How libmpv is built](../../CONTRIBUTING.md#how-libmpv-is-built).

| File | What it is |
|---|---|
| `build.sh` | The build (`pin` and `build` modes), the same in WSL and in the libmpv workflow. |
| `setup-ubuntu.sh` | One-time Ubuntu 24.04 setup for `build.sh`. |
| `requirements.txt` | The Python build tools' versions (installed into a venv in the work dir). |
| `pins.json` | The recipe commit and every source it fetches, pinned (written by `build.sh pin`). |
| `patches/` | Our changes to shinchiro's recipe, applied in order. |
| `keep-drop.md` | Every library the recipe builds: kept or dropped, and why. |
| `baseline.json` | What shinchiro's 20261111 libmpv could read (decoders, demuxers, protocols). |
| `dropped.json` | What our libmpv deliberately can't, each with its reason. |
