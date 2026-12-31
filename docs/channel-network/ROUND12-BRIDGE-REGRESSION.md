# Round 12 bridge regression and live status

Date: 2026-12-11  
Branch: `kettu/edesktopjinnangmiaojijinnangmiaoj`  
Review parent: `458c03e614418d03a0d0ba3489307db20389cbc5`

## Change

- Extracted the existing QR status text projection into `loginStatusText` so its in-progress state can be tested directly; production behavior is unchanged. The Steam retry phase still uses the same human-readable text and attempt counter, while QR creation text remains a preparation message.
- Added a protocol regression that places Steam in `steam_qr_retry` at attempt 2, checks the working session projection carries provider, generation, stage, cancelability, and `2/3`, and confirms neither QR creation nor retry text contains the “正在登录” label. Fixture QR/token values are checked absent from the projected session.
- Extended the native bootstrap regression to require the `jnd-login-state` message, its stage field, and the 400 ms bridge poll. Code review confirms the current request scope is retained and `MainWindow` applies its existing current-request/document guard before updating the QR panel.

This covers the requested intermediate-state bridge regression; it does not claim that an authorized live Steam QR was obtained.

## Verification

- Release x64 C# tests: **895 total, 893 passed, 0 failed, 2 skipped**. The skips require trusted non-production signing material.
- Visual Studio MSBuild 18.10.1 x64 Shell Release Rebuild: passed, 0 warnings, 0 errors. A preliminary `dotnet build` attempt could not load the SDK-bundled PRI task; rerunning with the installed Visual Studio MSBuild completed the full rebuild.
- `git diff --check`: passed.
- `csharp-components.lock.json` payload comparison: both files match their locked byte counts and SHA-256; no payload or lock entry was edited.
- A fresh isolated Release client from this worktree started and displayed the main game window. The desktop automation provider could not activate/click its target window, so this round did not open the Steam QR panel or make a live authorization request.

## Live conditions still pending

- This worktree has not established an approved Watt SOCKS5 listener or an attributable public Steam authentication relay. Do not use an unverified public proxy for credentials. The known local route remains constrained to the user's configured Watt listener, exact approved Steam endpoints, and validated TLS; OS proxy, DNS, hosts, certificates, or elevation were not changed.
- Steam QR acquisition, web sign-in, registration, authorization return, post-login game use, session restore/refresh/logout, proxy failure fallback, and network recovery remain **pending** until exercised through a working approved route and the security UI.
- All C01–C21 × L/U/R/F/O/E real result cells (126 total), GitHub product updater download integrity/fallback/network recovery, and trusted signed-package closure remain **pending**. Offline fixtures do not count as live authorization results.
- The domestic-use disclaimer and hidden-by-default advanced Watt port field remain as previously implemented. The acceleration boundary remains GitHub Release downloads and the specified official Steam authentication pages only; Steam traffic is not sent through a GitHub mirror.
- A's production startup/window/cache/resource checks and U's full settings, multi-DPI, physical-keyboard, and per-page loading verification remain with their owners.

No account secret, QR payload, cookie, token, or verification code was requested or recorded. No public relay, system network setting, formal install output, or release artifact was changed.
