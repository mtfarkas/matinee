# Changelog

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
