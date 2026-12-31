# Round 15 Steam login resource routing

Date: 2026-12-11
Branch: `kettu/edesktopjinnangmiaojijinnangmiaoj`
Parent: `8fbddd8`

## Finding and change

- Review round 10 found that the Steam login WebView's main document could open while its CSS and images remained incomplete. The Steam CONNECT and directed transport allowlists contained nine exact hosts, but not two resource hosts referenced by the official unauthenticated login page: `cdn.fastly.steamstatic.com` for CSS/scripts and `store.steamstatic.com` for images.
- An unauthenticated GET of `https://steamcommunity.com/login/home/` returned HTTP 200 and 121,140 bytes. The response referenced those two missing resource hosts. This confirms the allowlist gap; it does not verify the app's own WebView route or a complete QR/login flow.
- Added only those two exact hostnames to the shared SteamAuthentication target set. Existing port 443, purpose binding, loopback-only CONNECT bridge, end-to-end official TLS, direct fallback, and rejection of unlisted hosts remain intact. No wildcard CDN rule was added.
- Expanded both directed-route and Steam CONNECT policy tests. They accept the two page resource hosts and reject lookalike/attacker names (`attacker.fastly.steamstatic.com`, `steamstatic.com.attacker.test`).
- The CONNECT bridge no longer uses a browser-facing Basic proxy challenge or WebView2 proxy credentials; this remains the behavior from `1e07926`. With no approved relay configured, the route falls back to direct sockets and does not consume a Windows/system proxy.

## Verification

- Targeted x64 Release `DirectedTransportTests` + `SteamWebViewConnectProxyTests`: **48 passed, 0 failed**.
- Full x64 Release `Jinnangdai.Tests`: **903 total, 901 passed, 0 failed, 2 skipped**. The two skips need trusted non-production signing material, which is unavailable.
- Visual Studio MSBuild 18.10.1 x64 Release Shell Rebuild: succeeded (exit code 0).
- TypeScript/Vite production packaging ran as part of the x64 test build and succeeded.
- `jinnangdai.runtime.js`: 9,897,872 bytes, SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`; `daxiaochao.user.js`: 351,650 bytes, SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`. Both match `csharp-components.lock.json`.
- Current host read-only check found no listener on Watt's default local port 8868. No Steam relay was therefore available or enabled.
- Kettu's built-in browser did not open the Steam origin because the external-site access prompt timed out. No client window was running in the desktop app list. The product WebView was not rechecked after this allowlist change.

## Network-use disclosure and boundaries

- The user prohibited v2rayN integration. No v2rayN configuration or listener was read, no product setting was changed to use it, and no deliberate connection was made to that process. Kettu's app list did show a process named `v2rayN.exe`.
- The unauthenticated Steam page GET above used PowerShell `Invoke-WebRequest` without explicitly disabling the Windows system proxy. Its route cannot be determined from the captured result and may have inherited the user's system proxy. It carried no login, cookie, token, QR payload, or other supplied credential. No further external requests were made after recognizing this ambiguity. The product itself still does not consume the system proxy.
- Current settings code already shows the acceleration disclaimer in one shared first-use dialog and keeps the Watt port inside a collapsed Advanced Connection Settings expander. Settings migration selects the default Watt port 8868 when the stored port is invalid. It does not start or configure Watt Toolkit; enabling remains blocked until the local no-auth SOCKS5 listener responds. Public Steam relays remain unused because they would carry login traffic and no trusted, explicitly approved endpoint is available.
- The user's report that their local proxy can load Steam does not establish an approved app relay. Automatically adopting the system proxy or a v2rayN listener would exceed the approved application-scoped Watt adapter boundary.

## Still pending (not represented as passed)

- The new host rules need a real product WebView check for complete stylesheet/image loading, Steam QR creation, official web authorization, registration/login, post-login use, session restore/refresh/logout, expiry and recovery. No trusted relay and no real Steam login were available.
- All 21 entry points × L/U/R/F/O/E (**126 real result cells**) remain pending. One previously reported WeGame WeChat scan success is not evidence for the other lifecycle cells.
- Steam relay success/failure fallback/network recovery, GitHub product-update integrity/fallback/network recovery, and trusted signed-package closure remain pending. Offline fixtures and a public single-download checksum do not satisfy these checks.
- A-owned production cold/warm startup, repeated windows, restore, `.tmp` cleanup, multi-instance/ACL behavior, and matched x64 Release long-run resource trends remain pending.
- U-owned Splash adaptive sizing/scrollbar, shared QR modal and removal of misleading “正在登录” text before authorization begins, WeChat shared-modal integration, full native settings/terminal checks, DPI/physical-keyboard verification, and other view transitions remain pending. The channel branch did not alter those UI-owned files.
- No formal install output was created or replaced.
