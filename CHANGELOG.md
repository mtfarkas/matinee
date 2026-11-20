# Changelog

## [0.6.0](https://github.com/mtfarkas/matinee/compare/v0.5.0...v0.6.0) (2026-11-20)


### Features

* **core:** a slot table that schedules preview grabs ([0416d09](https://github.com/mtfarkas/matinee/commit/0416d098b2467cba382d42fd2177ba3cacf2c206))
* **core:** a UI-state file for window placement and grid choices ([d558fa8](https://github.com/mtfarkas/matinee/commit/d558fa8dfcacbfd3b0534d45a3e6b3778af48d15))
* **core:** an index of which collections contain an item ([1b8e110](https://github.com/mtfarkas/matinee/commit/1b8e1102fc5b2dd9141a44116380a2f0c03cf323))
* **core:** fixed preview slots and their gates ([ca1ddcd](https://github.com/mtfarkas/matinee/commit/ca1ddcd66a62881a079b6d7e5ed9979d23f26d5b))
* **core:** trickplay schedule, gate, frame store and read budget ([3b998ca](https://github.com/mtfarkas/matinee/commit/3b998ca5655358423423ea57373f5f0e70b72757))
* **core:** watched and favorite changes announced to every page, reverted on failure ([87a5ec5](https://github.com/mtfarkas/matinee/commit/87a5ec598c7e4f247f7e733089d0685d0ebd38f3))
* **jellyfin:** collections and favorites come through the item mapping ([c88882f](https://github.com/mtfarkas/matinee/commit/c88882f1b0a6de0453096ec07fe4314f80543ee0))
* **jellyfin:** episodes carry their season's ID and name ([363cc28](https://github.com/mtfarkas/matinee/commit/363cc287df8e6e817ea57a36671988580a5c8f00))
* **jellyfin:** mark items watched or favorite ([bc4c6f3](https://github.com/mtfarkas/matinee/commit/bc4c6f3c2aff42d050969649f6a950b4712d03be))
* **jellyfin:** read the server's trickplay images ([7af6cce](https://github.com/mtfarkas/matinee/commit/7af6cce27b10732a4b485a0950eb0d4140bb329b))
* **jellyfin:** sorted and filtered library pages, collection members, collections in search ([c55e90f](https://github.com/mtfarkas/matinee/commit/c55e90f7b936930af707c09916f2f452946ad3c1))
* **mpv:** a hidden libmpv that draws keyframes for seek-bar previews ([df8cefa](https://github.com/mtfarkas/matinee/commit/df8cefaeb8903b37134e2fefd632c3377151783b))
* **player:** a bounded disk cache for preview thumbnails ([ef7c517](https://github.com/mtfarkas/matinee/commit/ef7c517a13fa8429c0d5ab58bfba9a8e51ba3723))
* **player:** keep the PC and screen awake while playing ([8fae1f3](https://github.com/mtfarkas/matinee/commit/8fae1f38a8f0c90e3c741df0732cb231e0b2ee8f))
* **player:** preview frames as small JPEGs ([fd8cedc](https://github.com/mtfarkas/matinee/commit/fd8cedc6a6c1c20861c55f2de314ab29ae25cfe9))
* **player:** previews are fixed slots, filled from the start and grabbed under the pointer ([4688d76](https://github.com/mtfarkas/matinee/commit/4688d76ae91d093cc4869dd2bc9cc5a05d883a6e))
* **player:** seek-bar previews from the server's trickplay images or Matinee's own frames ([63ddf9a](https://github.com/mtfarkas/matinee/commit/63ddf9a738aef19fdde6d90b5bdcc500166857a6))
* **player:** subtitle and audio delay keys ([5dfe3c7](https://github.com/mtfarkas/matinee/commit/5dfe3c738eec5701e3dd8711fc9a8b2f80193bf4))
* **settings:** seek-bar preview storage, 200 MB by default, with an advisory below 100 MB ([b39aed6](https://github.com/mtfarkas/matinee/commit/b39aed603444a4f724782b80af6072084270bef2))
* **ui:** a refresh button and F5 reload the page, the libraries and the collections ([e7ecc29](https://github.com/mtfarkas/matinee/commit/e7ecc297cc1875931037fd316ca8e7a1e8df5784))
* **ui:** an episode links to its season and show, and a season to its show ([12a43ea](https://github.com/mtfarkas/matinee/commit/12a43ea3f01539aa42d5af764979fb86acc8192d))
* **ui:** browse collections and see which collections an item is part of ([20f9df8](https://github.com/mtfarkas/matinee/commit/20f9df8d670a23dcfa9ba82854aab7c0a81caa8c))
* **ui:** cards show a favorite badge beside the watched check ([9b4d35b](https://github.com/mtfarkas/matinee/commit/9b4d35b149e9a1035950f7427dbfcb9732884128))
* **ui:** remember the window's size and position ([531d5f3](https://github.com/mtfarkas/matinee/commit/531d5f33dec58d1f6122bf2f671cf8d7d2dfc274))
* **ui:** right-click a card to mark it watched or favorite ([03717de](https://github.com/mtfarkas/matinee/commit/03717defccaff8ad1402fa8961c1a22327429dcd))
* **ui:** sort and filter library grids, remembered per library ([ee5e360](https://github.com/mtfarkas/matinee/commit/ee5e3605a9ef1f1580f5a696a1d4d35cfcf7b020))
* **ui:** watched and favorite buttons on item pages; Home catches up after a change ([482e409](https://github.com/mtfarkas/matinee/commit/482e4093eedf710e21d5f7e47d6e4dd7a10b7f15))


### Bug fixes

* **core:** a failed grid save stays in memory, and a fast toggle never shows the middle choice ([4ac6fd9](https://github.com/mtfarkas/matinee/commit/4ac6fd9c8e2f68eaca8ad8c9dd4fc59a52a8c7f7))
* **core:** the ui-state store can flush its queued writes ([1b3c99f](https://github.com/mtfarkas/matinee/commit/1b3c99f8f4ff332c0440a2aa00de59b19b72f18e))
* **core:** ui-state.json skips null entries and saves grid choices off the UI thread ([dd4db29](https://github.com/mtfarkas/matinee/commit/dd4db29a46ff1c1f24963faabdb784dedf8ba40b))
* **mpv:** the preview mpv drains its events and its teardown is time-limited ([d2a4dc8](https://github.com/mtfarkas/matinee/commit/d2a4dc808a6ef0029e74006965e2457f3ba7c7d2))
* **player:** a hover result the pointer moved away from is never shown as the exact preview ([2422c23](https://github.com/mtfarkas/matinee/commit/2422c2311bb8cbd8b09cdc01ce4991b914c98dea))
* **player:** a seek-bar preview never shows a frame from another part of the video ([51c772b](https://github.com/mtfarkas/matinee/commit/51c772b4fdfe682d6b1c755258d9f218059373ae))
* **player:** closing never waits on previews ([2ae9a07](https://github.com/mtfarkas/matinee/commit/2ae9a078c7da43a3c8e563daa5a8deade0b3506a))
* **player:** previews start only once the video plays, and the hidden mpv is made off the UI thread ([35d2038](https://github.com/mtfarkas/matinee/commit/35d20382da08c133454c0c36773ec3474898a2c2))
* **player:** scrubbing reuses the preview image instead of making one per pointer move ([17a7ff0](https://github.com/mtfarkas/matinee/commit/17a7ff0bc9cca1f9dcaefdc17b55bfbaf55b56e3))
* **player:** seek-bar previews are opaque ([26dc6b7](https://github.com/mtfarkas/matinee/commit/26dc6b745e40eaff203ec99c26853b05ab7929be))
* **player:** server trickplay sheets stay small in memory, and their fetches stop on dispose ([56a8c62](https://github.com/mtfarkas/matinee/commit/56a8c62acc1fa94e835458afcc8ae570dc68b4ca))
* **player:** the background pass's read budget estimates frame cost from the bitrate ([72bea73](https://github.com/mtfarkas/matinee/commit/72bea7328fe6134361763bf6b6092ec8a2e6701d))
* **player:** the preview shows the hovered slot's thumbnail and never swaps it ([5b8dc5e](https://github.com/mtfarkas/matinee/commit/5b8dc5e89218f723473ac20edfb7ac582e0baa57))
* **player:** trimming the preview cache never runs on the UI thread ([79b7b43](https://github.com/mtfarkas/matinee/commit/79b7b43b1be9aa6bff7a3efb72a50e835706cb41))
* **ui:** a quick second sort change keeps the spinner, and old query tokens are freed ([719f7e5](https://github.com/mtfarkas/matinee/commit/719f7e563f6e7baa209f829603d0c1e5cec74e2a))
* **ui:** a recently added episode's card names its show and episode ([beb3b19](https://github.com/mtfarkas/matinee/commit/beb3b192f2802dc401f0690df806d3e152608131))
* **ui:** a restored window lies fully on its screen ([d5b33fa](https://github.com/mtfarkas/matinee/commit/d5b33fa4fa51c32c8445b9c6e2c04413be25eb34))
* **ui:** an episode poster without a show name shows its name once ([47cb17f](https://github.com/mtfarkas/matinee/commit/47cb17fa2fc5a495a5a5abe95ef3553ae6b9e52f))
* **ui:** closing while minimized remembers a maximized window ([7581fc5](https://github.com/mtfarkas/matinee/commit/7581fc52b2dd5316864956048bfc3bc2008a1907))
* **ui:** library cards made while scrolling show recent watched/favorite changes ([97abbb8](https://github.com/mtfarkas/matinee/commit/97abbb8603150a9abd018eda5426ff1031c90888))
* **ui:** long show and season names in the episode links end in an ellipsis ([4b9b659](https://github.com/mtfarkas/matinee/commit/4b9b6597b212cbcf16af7e3f0c2493b9099c7338))
* **ui:** marking a season or show watched updates its episode and season cards ([c057e66](https://github.com/mtfarkas/matinee/commit/c057e668bb8de4a50b13dd033ce89ddff4cbfd24))
* **ui:** refresh shows a library's new name in the rail ([91bf5e6](https://github.com/mtfarkas/matinee/commit/91bf5e6e4f90a03f7bda0b9a36da7c4cd91e2f1f))
* **ui:** refreshing a library grid keeps its scroll position ([033b4a4](https://github.com/mtfarkas/matinee/commit/033b4a4848a6edbd0563b28b5818c94d8b1e4f53))
* **ui:** refreshing Settings keeps keywords typed but not yet committed ([6c000c6](https://github.com/mtfarkas/matinee/commit/6c000c6547185246764d049104c3ba614bf97051))
* **ui:** the refresh button has its own two-arrow icon ([ceb3eda](https://github.com/mtfarkas/matinee/commit/ceb3eda0e2efb5bf66e3218dd9a035c6f7e118fb))
* **ui:** the season link opens nothing once the user has moved on, and says when the season is gone ([98e5485](https://github.com/mtfarkas/matinee/commit/98e548578620fe5d47563c095c53c7dcf4d6da9e))
* **ui:** the sort dropdown uses a compiled binding ([63e6582](https://github.com/mtfarkas/matinee/commit/63e658238c8ea00a502ad8891274b29b0f1e7188))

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
