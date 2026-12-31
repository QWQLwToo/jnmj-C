# Round 10 live verification status

Date: 2026-12-11
Branch: `kettu/edesktopjinnangmiaojijinnangmiaoj`
Product implementation under check: commit `6e0adb9`

This note records a fresh Release run and the limits of the real-channel check. It does not claim that Steam or the 21-entry channel matrix passed.

## Checks completed

- Ran `dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 --no-restore`: 895 total, 893 passed, 0 failed, 2 skipped. The skipped signed-download cases need non-production trusted signing material.
- Rechecked the two locked WinUI payloads byte-for-byte by length and SHA-256: `jinnangdai.runtime.js` 9,897,872 bytes / `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`; `daxiaochao.user.js` 351,650 bytes / `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`. Both match `csharp-components.lock.json`.
- Launched the current x64 Release client from the branch output with a fresh, isolated user-data root under the OS temporary directory and no diagnostic-network restrictions. Kettu's desktop capture showed one visible 1,348 × 831 client window at on-screen bounds. Its normal game surface loaded and showed an empty, unauthenticated account state.
- The desktop tool refused to foreground that window because another HWND owned the foreground. Background clicks on the account label and the in-page “其他登录” control did not navigate. The client was not taken to Steam authorization, and this attempt did not reproduce or clear `ValidProxyAuthenticationRequired`. The user was asked to activate the visible client or take over the official login interaction.
- A local read-only process/socket check found no Watt process and no listener on the default loopback SOCKS5 port 8868.
- `git diff --check` passed; the current Payload files still match their lock entries.

## Protocol and acceleration handoff

- Reuse the round 9 code and regression evidence for QR status presentation, the shared WeChat HeroUI dialog, the Steam Basic proxy-challenge parser, and the first-use acceleration disclosure. Those checks are implementation and offline/native-smoke evidence; they are not a live Steam authorization result.
- The public GitHub fallback is the GH-Proxy service already constrained by `PublicGithubReleaseMirror` to this product's public Release assets. It does not carry Steam traffic or credentials; the app requires the official GitHub API digest and falls back to the official download when the mirror fails. A public download proxy is a separate operator and not an authenticated Steam relay.
- No verifiable, approved public Steam credential relay was established in this round. Keep Steam acceleration limited to the user-configured local Watt SOCKS5 route, exact Steam TLS host allowlist and port 443. The current machine has no listener on 8868, so live proxy routing, fallback and network recovery remain pending. Do not infer listener ownership from a SOCKS5 handshake.
- No system proxy, DNS, hosts, certificate, privilege, account or formal-install state was changed. No credentials, QR payloads, authorization codes, Cookies or tokens were requested or recorded.

## Still pending

- C01–C21 × L/U/R/F/O/E: all 126 real authorization, use, restore/refresh, expiry, logout and recovery cells remain pending. A previous user report of a successful WeChat scan is scan-only evidence and does not fill the exchange/session/use cells for the current Release build.
- Steam: secure page load, registration/sign-in, authorization return, post-login use, an approved and running Watt route, its direct fallback, and network recovery remain pending.
- GitHub: a product update through the actual client, verified download, mirror failure and direct fallback, network recovery, and a trusted non-production signature closure remain pending. The two signing-dependent tests remain skipped.
- Do not substitute an offline fixture, a direct browser page, or a one-off public digest check for these product-level results.
- Production start/restore/cache cleanup/Release resource trend are still A's items. Complete native settings, mixed-DPI and physical-keyboard checks are still U's items; the interrupted round 9 settings smoke remains incomplete and is not evidence of a product defect.

No product source changed in this round. After the user completes or declines the secure visible-window interaction, close the isolated client and remove its fresh temporary test-data root before handing it off.
