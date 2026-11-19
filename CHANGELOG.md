# Changelog

## [0.5.0](https://github.com/mtfarkas/matinee/compare/v0.4.1...v0.5.0) (2026-11-19)


### Features

* **diagnostics:** a local, size-capped, redacted error log for unexpected errors, playback failures and mpv warnings ([9cac4bf](https://github.com/mtfarkas/matinee/commit/9cac4bf7681bd72fac4ca88147dac554d3f69c52))


### Bug fixes

* **diagnostics:** a Home closed before it loaded isn't marked interactive ([6ac3ddb](https://github.com/mtfarkas/matinee/commit/6ac3ddbc5c0893ee393603e75b7e716a161977f8))
* **diagnostics:** a Home that failed to load isn't marked interactive ([633453d](https://github.com/mtfarkas/matinee/commit/633453d1382778536d10bf2bcf9f62949d64659d))
* **diagnostics:** a rollover that can't replace matinee.1.log no longer drops entries ([a50f0e1](https://github.com/mtfarkas/matinee/commit/a50f0e16ff46fd571d25c3b2cf19601952eccd68))
* **diagnostics:** the error log never throws and caps each category at 20 entries a minute ([4b881fe](https://github.com/mtfarkas/matinee/commit/4b881fe15298c8c29d009dfb9593a8b11dcb9bbc))
* **images:** a disk-cache eviction error no longer hides the image that was just downloaded ([30eb92a](https://github.com/mtfarkas/matinee/commit/30eb92a65d981cb4c28002a753d783518019e99d))
* **images:** an image downloaded twice is counted once in the disk cache's size ([4427c9d](https://github.com/mtfarkas/matinee/commit/4427c9d623d025596f701042e0356f8f60e8b879))
* **images:** eviction uncounts the size of the file it actually deletes ([c9ed1d8](https://github.com/mtfarkas/matinee/commit/c9ed1d8f74f97ab554173493ba5a2a7e0ad57a61))
* **player:** seek-bar marks aren't rebuilt for sub-second duration changes ([e706171](https://github.com/mtfarkas/matinee/commit/e7061715d78a8b198ad52069fbfc449d1a308bde))
* **settings:** reopening Settings waits for the save the last page started ([26fbe57](https://github.com/mtfarkas/matinee/commit/26fbe575f306ed8d72dc3957200283be6ff36e3c))
* **ui:** an expired session goes to login even when token.bin can't be deleted ([39d9314](https://github.com/mtfarkas/matinee/commit/39d9314a3738606d697daf969f016ef3f9836029))
* **ui:** Home and Series observe every request they start, so a failed load raises no stray notice ([da65cf2](https://github.com/mtfarkas/matinee/commit/da65cf250e978517d907e07edcf1444933164af3))
* **ui:** Home's Recently added rows start as soon as the libraries arrive ([853de8b](https://github.com/mtfarkas/matinee/commit/853de8bd9fb977fe78a1eb6ee12a3735e49f5e8e))
* **ui:** vertical scroll bar thumb moved opposite to scroll direction ([e87ea94](https://github.com/mtfarkas/matinee/commit/e87ea94ee0447e65acbca6c2dafc7ee7843075dd)), closes [#3](https://github.com/mtfarkas/matinee/issues/3)
* **ui:** vertical scroll bar works in the opposite direction ([e40d6dd](https://github.com/mtfarkas/matinee/commit/e40d6dda905357bb796e34297fe781ddc3437933))

## [0.4.1](https://github.com/mtfarkas/matinee/compare/v0.4.0...v0.4.1) (2026-11-19)


### Bug fixes

* **app:** background faults are reported, file catches cover access errors ([ff12704](https://github.com/mtfarkas/matinee/commit/ff12704f3ec4b70f6957c83473698ddaeeee3c93))
* **app:** clicking the video from another app keeps the frame active; StartupTrace tests share a collection ([dd59f76](https://github.com/mtfarkas/matinee/commit/dd59f76070c2b144694e6f3e074a41879a3bd3ab))
* **app:** image cache races, evicted files re-downloaded, image loads never fault ([2d555ba](https://github.com/mtfarkas/matinee/commit/2d555ba1e5e91f7a5bca98dd03bab7aab23c3406))
* **app:** root screens built on the UI thread, Quick Connect survives timeouts, no null track picks, honest startup test ([db28611](https://github.com/mtfarkas/matinee/commit/db28611267d6238553026cbba1eb1bc730f068bc))
* **build:** build tests start Windows PowerShell without PowerShell 7's inherited module path ([8c3e6f9](https://github.com/mtfarkas/matinee/commit/8c3e6f90ddca3cc0c8dda7ed2d6bbbba2f549ecb))
* **ci:** release notes keep their lines; release-please can label; fetch-deps falls back to HTTPS when gh fails ([df40070](https://github.com/mtfarkas/matinee/commit/df4007006142e9033753f0f934fbe8e552180bc6))
* overlay activation flag can't stick; seeking back during the end report cancels autoplay ([6453b3f](https://github.com/mtfarkas/matinee/commit/6453b3f7bfdf9a584f39e7b884733b2340163df4))
* perf probe picks libraries by id and gives up when Home never loads; sturdier publish script; plan 2 notes closed ([925b3a7](https://github.com/mtfarkas/matinee/commit/925b3a74a69a88a5e603ccb3a35afd82b03c7c1a))
* sparse settings file, unknown subtitle mode, no leftover tmp, keywords kept when leaving Settings ([d2254d2](https://github.com/mtfarkas/matinee/commit/d2254d28e2e3ac10aa1a40deeb083d7a7e332819))
* trailing position post, segments don't hold up Playing, mpv destroyed only after its thread stops, escaped URLs ([0bc3aa0](https://github.com/mtfarkas/matinee/commit/0bc3aa04ab653d6898573e0567996a23b9a9dfb9))
