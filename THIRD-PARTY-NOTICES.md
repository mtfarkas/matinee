# Third-party notices

Matinee's own source code is released under the MIT License (see `LICENSE`). This package also contains the
third-party components below.

## libmpv (`libmpv-2.dll`) — GPL-3.0-or-later

- **What:** mpv's client library, built by [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake),
  release `20261111` (asset `mpv-dev-x86_64-20261111-git-bcde6b93cc.7z`).
  - mpv `v0.42.0-38-gbcde6b93c`, commit `bcde6b93cc`.
  - FFmpeg `N-128766-gcd4e96eb3`.
- **Licence:** **GNU General Public License, version 3 or later.**
  - mpv is built in its GPL configuration.
  - The FFmpeg inside it is configured with `--enable-gpl --enable-version3`.
  - It includes GPL libraries such as x264, x265, rubberband and libdvdnav.

  The full text of the GPL version 3 is in `COPYING.GPL.txt`.
- **What this means for this package:**
  - Because this package contains libmpv, it is distributed as a whole under the terms of the GPL version 3.
  - You may copy, change and pass it on under those terms.
  - Matinee's own source code stays available under the MIT License on its own.
  - You may replace `libmpv-2.dll` with your own build of libmpv.
- **Source code:**
  - Upstream:
    - mpv: <https://github.com/mpv-player/mpv> (commit `bcde6b93cc`);
    - the build scripts, which pin the bundled libraries: <https://github.com/shinchiro/mpv-winbuild-cmake> (tag `20261111`).
  - Written offer: for at least three years from the date you received this package, the distributor will provide
    the corresponding source for this libmpv build on request, for no more than the cost of physically providing it.
    Ask whoever gave you this package. The Matinee project keeps a copy alongside each release.

## Avalonia — MIT

Copyright (c) AvaloniaUI OÜ and contributors. <https://github.com/AvaloniaUI/Avalonia/blob/master/licence.md>

## CommunityToolkit.Mvvm — MIT

Copyright (c) .NET Foundation and Contributors. <https://github.com/CommunityToolkit/dotnet/blob/main/License.md>

## SkiaSharp — MIT

Copyright (c) 2015–2016 Xamarin, Inc.; Copyright (c) 2017–2018 Microsoft Corporation.
<https://github.com/mono/SkiaSharp/blob/main/LICENSE.md>

## HarfBuzzSharp — MIT

Copyright (c) Microsoft Corporation. <https://github.com/mono/SkiaSharp/blob/main/LICENSE.md>

## .NET runtime — MIT

Copyright (c) .NET Foundation and Contributors. <https://github.com/dotnet/runtime/blob/main/LICENSE.TXT>
