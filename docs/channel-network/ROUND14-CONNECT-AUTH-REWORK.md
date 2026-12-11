# Round 14 Steam CONNECT authentication rework

Date: 2026-12-11  
Branch: `kettu/edesktopjinnangmiaojijinnangmiaoj`  
Parent: `dd100cb`

## Finding and change

- Round 13's Basic authentication alias change did not fix the reported failure. The user-provided sanitized trace showed `credentialsProvided=True; localProxyUri=True; basicChallenge=True`, followed by `ValidProxyAuthenticationRequired`, and later `credentialMatched=true; headerKind=proxy; targetClass=steam`. This confirms a CONNECT attempt was accepted, but not that Steam's page and all its subresources could load.
- Removed browser-facing Basic challenge/credential handling from the dedicated CONNECT bridge. It binds only to IPv4 loopback on a random port, accepts only the exact Steam authorization host allowlist (and the single exact game OAuth callback host), and permits only TLS 443. It never forwards CONNECT headers to the origin. Out-of-scope hosts still receive 403; malformed requests and ports still receive 400; relay-open failures still return sanitized 502.
- Removed the WebView2 BasicAuthenticationRequested handler for this Steam environment. This avoids asking Chromium to retry proxy authentication for the app-owned loopback bridge. It is not an authorization bypass to a general-purpose proxy: the listener has no arbitrary destination route and still uses the application's explicit Steam/GitHub purpose routing.
- The user explicitly prohibited connecting v2rayN. No v2rayN configuration was read and no connection was made to its listener. The app's own route log marked Steam page requests `Direct`. No system proxy, DNS, hosts, certificate, permission, or external public relay was changed or used.
- The user also reported a visible Splash scrollbar. This channel branch does not own Splash layout; the issue is handed to the UI/startup owners with the screenshot context, without changing their files.

## Verification

- `SteamWebViewConnectProxyTests`: **15/15 passed**, including CONNECT without an auth challenge, unchanged opaque TLS byte forwarding, exact-host rejection, ignored auth headers, callback direct-only routing, and sanitized 502 behavior.
- Full x64 Release C# suite: **895 total, 893 passed, 0 failed, 2 skipped**. Both skips require unavailable trusted non-production signing materials. A first full test invocation overlapped a Shell rebuild and hit a shared intermediate-output race; rerunning the full suite serially after the rebuild passed.
- Visual Studio MSBuild 18.10.1 x64 Shell Release Rebuild: **passed, 0 warnings, 0 errors**.
- `git diff --check`: passed.
- `jinnangdai.runtime.js`: 9,897,872 bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`; `daxiaochao.user.js`: 351,650 bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`. Both match `csharp-components.lock.json` byte-for-byte and by digest.
- In a fresh isolated Release client, the Steam official web authorization page navigated twice without `ValidProxyAuthenticationRequired`; runtime events identified both requests as **Direct**, not relayed. The user screenshot and observed page showed incomplete default styling and failed image content with a scrollbar. A successful top-level navigation is therefore not a successful Steam login-page or login-flow acceptance. No login credentials or authorization were entered by the agent.
- The isolated client was closed during this round; no account secrets were entered in its data root. No user account, Steam QR authorization, Steam registration/post-login use, or approved relay path was completed.

## Still pending

- Steam QR still needs a real attempt; previous user observation reported it stuck at “正在获取二维码”. Steam web rendering and all subresources require further diagnosis. The app's direct route does not use the user's local v2rayN, per the user's instruction, and there is no approved Watt/Steam relay listener in the current environment. Do not substitute an unverified public node for Steam credentials.
- C01-C21 × L/U/R/F/O/E (126 live result cells), all real channel authorization/restore/refresh/logout/expiry/recovery/post-login use, Steam registration/login/post-login use through an approved route, GitHub product-update integrity/fallback/network recovery, and trusted signed-package closure remain **pending**. Offline fixtures, one earlier WeGame WeChat QR success, and top-level Steam navigation do not count as a pass for these items.
- No product-level GitHub update/download or signature run was performed in this round. The public mirror remains limited to eligible public GitHub Release downloads and is not used for Steam pages.
- A-owned production cold/warm startup, repeated windows, `.tmp` cleanup, and Release resource trends remain pending. U-owned complete settings/terminal checks, mixed DPI, physical keyboard, QR dialog behaviors, transitions, and Splash scrollbar/adaptive layout remain pending for their owner and later integration review.
- The user's requirement that acceleration notice appear in the first-use shared dialog and Watt port remain hidden by default is preserved; no UI behavior changed here.
