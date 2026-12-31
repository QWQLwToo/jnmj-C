# Round 11 code and live status

Date: 2026-12-11  
Branch: `kettu/edesktopjinnangmiaojijinnangmiaoj`

This round applies the requested bounded Steam QR retry feedback and narrows proxy-auth diagnostics. It does not claim that Steam acceleration or any real channel authorization passed.

## Changes in this round

- `steam.js` gives transient Steam QR network failures at most four total attempts, with bounded backoff. The active attempt publishes a retry phase between attempts. After the final failure the existing retryable terminal error is shown.
- The shared status projection renders the intermediate Steam retry phase and attempt count instead of leaving the QR panel indefinitely at “正在获取二维码”.
- `SteamWebViewConnectProxy` now exposes focused URI and Basic-challenge predicates for validation. Its ephemeral credentials are offered only for the exact loopback proxy authority/path, without query or fragment, and the expected Basic challenge.
- Steam WebView proxy-auth diagnostics contain only three booleans: whether credentials were provided, whether the challenged URI matched the local proxy, and whether the challenge was Basic. No URI, challenge text, password, cookie, or token is logged.
- The Steam WebView failure panel now explains `ValidProxyAuthenticationRequired` in actionable, non-secret terms.
- Regression coverage checks the four-attempt QR failure path, its retryable terminal snapshot, and loopback proxy URI/challenge boundaries.

## Verification

- Release C# suite on this source: **895 total, 893 passed, 0 failed, 2 skipped**. Both skipped tests require non-production trusted signing material.
- Visual Studio MSBuild x64 Release Shell `Rebuild`: succeeded. Vite production build (`tsc --noEmit && vite build`, from `src-ui`): succeeded.
- Kettu browser: opened the Steam QR interaction fixture at HTTP 200 and checked its initial QR creation state. This fixture is UI evidence only; the live failed state below came from the isolated Windows Release client.
- `git diff --check`: passed.
- Locked WinUI payloads remain byte-for-byte consistent with `csharp-components.lock.json`: `jinnangdai.runtime.js` 9,897,872 bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`; `daxiaochao.user.js` 351,650 bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`.
- A fresh isolated x64 Release client reached the Steam QR dialog. Its live screen first showed “正在获取二维码”, then moved to “二维码暂不可用 / 无法连接 Steam” with “重新获取二维码”. This confirms the visible terminal failure and retry affordance; no QR was obtained and no authorization was performed.
- A local read-only check found no Watt/SteamTools process and no listener on loopback port 8868. Therefore this screen is not evidence for the Watt route, relay fallback, Steam WebView proxy authentication, or a successful accelerated request. The separate prior `ValidProxyAuthenticationRequired` report remains unresolved pending a usable approved route.
- The diagnostic logs contain no Steam QR response body, QR payload, credential, cookie, or token. The client was not driven through an authenticated session.

## Acceleration boundary and live conditions

- The approved implementation boundary remains the user's local Watt SOCKS5 listener, exact Steam authentication hosts, TLS port 443, and certificate-validated end-to-end destination TLS. It does not alter OS proxy/DNS/hosts/certificate settings or request elevation.
- In this round the default listener at `127.0.0.1:8868` is absent, so the Steam QR request followed the available direct route and failed. Enabling the Watt-only setting correctly remains unavailable until its listener can be probed. This is a missing environmental prerequisite, not proof that the relay works.
- No operator-attributable, authorized public Steam credential relay with documented scope, privacy, availability, and terms was established. No unverified open proxy was introduced into an authentication route. A public GitHub download mirror is a separate path and must never be used for Steam traffic.
- GH-Proxy remains limited to eligible public GitHub Release update assets, after official metadata validation, with the application's existing digest/signature checks and direct fallback. Product-level update, fallback, and network-recovery evidence is still outstanding.
- The shared first-use domestic-use disclaimer and hidden-by-default advanced Watt port control remain in the prior implementation; this round did not alter UI-owned files.

## Still pending; do not mark as passed

- Steam QR acquisition, official web sign-in, registration, authorization return, post-login use, session refresh/restore/logout, and recovery over both direct and an approved live Watt route.
- The exact production `ValidProxyAuthenticationRequired` route with a working approved local listener, including auth-challenge handling, failure fallback, and recovery.
- C01–C21 × L/U/R/F/O/E: all **126** live result cells remain unfilled; offline fixtures do not count as live authorization evidence.
- GitHub product update download integrity, failure-to-direct fallback, recovery after network restoration, and a trusted non-production signed-package closure. The two signature-dependent tests remain skipped.
- Production startup/cache/resource checks owned by A and native settings, mixed-DPI and physical-keyboard checks owned by U remain assigned to those branches.

No secrets were requested, moved between hosts, or recorded. No public node, system network setting, formal install output, or release artifact was changed.
