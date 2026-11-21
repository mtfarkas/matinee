# build/libmpv

The check a newer libmpv has to pass before it replaces the current one (see
[CONTRIBUTING.md → libmpv](../../CONTRIBUTING.md#libmpv)).

| File | What it is |
|---|---|
| `baseline.json` | What shinchiro's 20261111 libmpv can read: decoders, demuxers and protocols. |
| `dropped.json` | Anything a newer libmpv may lack, each with its reason. Empty today. |

`LibmpvCapabilityTests` (in `tests/Matinee.Mpv.Tests`) fails when the pinned libmpv is missing an entry of the
baseline that `dropped.json` doesn't list. Subtitle decoders aren't covered (mpv doesn't report them); check those by
hand, as CONTRIBUTING.md describes.
