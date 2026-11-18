# Matinee

A calm, fast desktop player for your [Jellyfin](https://jellyfin.org) server, built with .NET and Avalonia. It always
direct-plays through mpv and never asks the server to transcode.

Matinee is for people whose server can't, or shouldn't, transcode (a Raspberry Pi, say). It aims for an
Infuse-like experience: quick to open, light on resources, and out of the way while you watch.

> **Status: early development.** Signing in and browsing work. Playback (mpv) is the next milestone, so for now
> pressing Play only says so. Windows 10/11 x64 first.

## Features

**Working now:**
- Sign in with username and password, or with Quick Connect. The server address is checked first, and Jellyfin's
  default port is tried if you leave it out. The access token is stored with Windows DPAPI.
- A sidebar rail built from your libraries, plus Home (Next Up, Continue Watching, Recently added), virtualized
  poster grids, series → season → episode pages, and search.
- Details pages with audio and subtitle pickers, Resume / Start over, and the file's bitrate.
- **Per-show track memory.** Your audio and subtitle choice is remembered for each series and picked again on the
  next episode. It matches by language and by the track's title, ignoring the release-group credits that change
  from episode to episode, and never by track number.
- Images are requested resized and cached on disk and in memory (with a bounded memory budget), at most four
  downloads at a time, so a modest server isn't flooded.

**Planned:**
- Playback through libmpv: hardware decoding, HDR, overlay controls, skip intro/credits, autoplay next, and
  progress sync with the server.
- A settings page, a performance pass, and packaging.

## Requirements

- Windows 10 or 11, x64
- A Jellyfin server, version 10.10 or newer
- To build: the [.NET 10 SDK](https://dotnet.microsoft.com/download)

## Build and run

```bash
dotnet build Matinee.slnx
dotnet run --project src/Matinee.App
```

Run the tests (Core, the Jellyfin client, and the app's view models plus headless UI tests):

```bash
dotnet test Matinee.slnx
```

Matinee keeps its local data in `%LOCALAPPDATA%\Matinee`: settings, the account (without the token), per-show track
memory, the token encrypted with DPAPI, and the image cache.

### libmpv

libmpv isn't in this repository. The video overlay spike under `spikes/` expects a `libmpv-2.dll` in `lib/mpv/`
(git-ignored). The pinned build is the `mpv-dev-x86_64` asset from
[shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake/releases), release `20261111`.

## Project layout

| Path | What it is |
|---|---|
| `src/Matinee.Core` | Models, track selection and memory, skip-segment detection, next-episode logic, settings. No UI or platform code. |
| `src/Matinee.Jellyfin` | The Jellyfin API client, behind an `IMediaServer` interface so other servers can be added later. |
| `src/Matinee.App` | The Avalonia app. |
| `tests/` | xUnit tests for each project. |
| `spikes/VideoOverlaySpike` | A throwaway proof of the mpv video and overlay window approach. |
| `docs/superpowers/` | The design, implementation plans, the spike verdict, and notes. |

The design is in [docs/superpowers/specs/2026-11-17-matinee-design.md](docs/superpowers/specs/2026-11-17-matinee-design.md).

## Privacy

Matinee talks only to the server you sign in to. The access token is sent only in the `Authorization` header, never
in a URL, and it's never written to logs.

## License

Matinee's source code is released under the [MIT License](LICENSE).

The shinchiro libmpv builds include GPL-licensed components. libmpv isn't part of this repository, but a build of
Matinee distributed together with such a `libmpv-2.dll` is subject to the GPL.
