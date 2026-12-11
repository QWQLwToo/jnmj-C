# Steam WebView CONNECT route rework

Status (updated 2026-12-11): production Steam CONNECT wiring implemented, with an opt-in loopback SOCKS5 adapter and a separate opt-in public GitHub Release fallback. The exact Steam host list now includes two official page resource hosts discovered from the unauthenticated login page: `cdn.fastly.steamstatic.com` (CSS/scripts) and `store.steamstatic.com` (logo). Real Steam acceleration remains **pending** a usable trusted local relay and real accounts. The public GitHub gateway passed one real public-asset GET/digest comparison, not the complete product acceleration/recovery acceptance. Latest checks: `ROUND15-STEAM-RESOURCES.md`.

## Production route

- Steam official web authorization now creates a dedicated WebView2 environment and data root, separate from the shared shell and game browsing environment. The environment uses the existing isolated, InPrivate authorization profile flow.
- A per-process listener binds only to IPv4 loopback on an ephemeral port. The WebView receives the endpoint, never a proxy credential. Browser-facing Basic challenges and WebView2 credential callbacks were removed after WebView2 surfaced `ValidProxyAuthenticationRequired` on retry.
- CONNECT accepts TLS port 443 only. The first request header is bounded to 8 KiB, active clients are bounded to 24, request setup has a five-second deadline, and the outer relay connection has its transport deadline. User data is not written to the listener or the ordinary event stream.
- Only the eleven exact Steam hosts listed in `PUBLIC-ACCELERATION.md` use `SteamAuthentication` and `PreferApprovedRelay`; there is no wildcard-subdomain acceleration. Other destinations must pass the application's existing authorized-login host policy and use `ChannelAuthentication` with `DirectOnly`. Other hosts receive 403 before a tunnel is opened. The added resource hosts have focused allowlist tests; the complete Steam login/registration resource set is not yet verified in a real flow.
- CONNECT hands the raw stream to `IDirectedTransport`; WebView2 establishes and validates the official destination TLS connection end to end. There is no local certificate, TLS inspection, OS proxy/DNS/hosts change, driver, administrator requirement, or copied SteamTools implementation.
- Channel requests, the Steam WebView bridge, and GitHub update/download service now share `DirectedTransport.Shared`, so one explicitly approved relay configuration can cover Steam and the exact GitHub update asset targets. SteamTools research and GPL boundary remain in `STEP-HANDOFF.md`.
- Relay failure is surfaced as a generic 502 to the browser while the transport classifies the error and performs its direct fallback. Cancellation is propagated; it does not initiate a second download or credential flow. In diagnostic runs the bridge refuses external tunnels. A missing relay therefore does not consume the user's system proxy; only the separately opt-in Watt loopback listener is used by the approved relay path.

## What is still needed for real acceleration

The product starts with both acceleration choices disabled. The user may opt in to a loopback SOCKS5 no-auth port after accepting the domestic-use notice; no system network changes, credentials, external binaries, or administrator privileges are introduced. This is a compatibility adapter, not evidence that Watt Toolkit exposes such a listener: upstream proxy settings alone do not establish whether that port is a listener or an upstream proxy. No Watt service is installed/running here. Its real operator, privacy/retention terms, cost and traffic capacity remain unverified; an external proxy adapter alone does not satisfy the full built-in Steam acceleration requirement. No unknown public proxy is used for Steam credentials.

The separate GH-Proxy option is limited to this project's public GitHub Release assets, requires an independently obtained official SHA-256, and is tried only after an official download network failure. Metadata stays direct-only. Mirror network failure retries the original official URL once; cancellation, out-of-scope redirects and integrity failure do not retry or replace the old package. Disabling the mirror cancels active production requests and blocks late commit; each attempt has a scoped client. See `PUBLIC-ACCELERATION.md` for the user notice, source links and trust limits.

Real Steam QR/web/register/use, real node TLS trust, network loss/recovery, product update flow and product signature verification remain pending. The 21 real login entry matrix remains pending; offline protocol coverage is not a real account pass. A prior standalone real GH-Proxy public download matched official bytes/hash; no installer was saved or executed and no speed improvement is claimed.

## Verification

The table below preserves the previous CONNECT-only pass. Current expanded-suite/build/browser evidence is in `ROUND4-RESULTS.md` and supersedes its counts.

| Check | Result |
|---|---|
| `SteamWebViewConnectProxyTests` local protocol suite | 11/11 passed: Basic challenge, exact endpoint/realm credentials, TLS byte relay, official host boundary, non-Steam approved login hosts direct-only, wrong credentials, duplicate headers, wrong port, sanitized transport failure. |
| x64 `Jinnangdai.Tests` | 827 passed, 2 skipped for missing non-production signing material, 0 failed. |
| x64 Debug and Release Shell build with `F:/VisualStudio/Enterprise/MSBuild/Current/Bin/MSBuild.exe` | Both passed, 0 warnings, 0 errors. The adjacent `dotnet build` attempt stops at the known absent Windows App SDK PRI task assembly; this is a host/tool selection issue, not a skipped task in the successful VS build. |
| Real credentials / relay / physical desktop / full WebView Steam login | Not run; no account or approved relay endpoint was supplied in the environment. |
