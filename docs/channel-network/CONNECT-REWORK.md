# Steam WebView CONNECT route rework

Status: implemented on the channel branch; offline and host-build checks recorded below. Real Steam/GitHub acceleration remains **pending** an approved relay endpoint and operator/privacy/traffic authorization.

## Production route

- Steam official web authorization now creates a dedicated WebView2 environment and data root, separate from the shared shell and game browsing environment. The environment uses the existing isolated, InPrivate authorization profile flow.
- A per-process listener binds only to IPv4 loopback on an ephemeral port. The WebView receives the endpoint, never the proxy credential. A random in-memory credential is supplied only for a matching Basic challenge from that exact loopback endpoint and realm.
- CONNECT accepts TLS port 443 only. The first request header is bounded to 8 KiB, active clients are bounded to 24, request setup has a five-second deadline, and the outer relay connection has its transport deadline. User data is not written to the listener or the ordinary event stream.
- Destinations below `steamcommunity.com`, `steampowered.com`, or `steamstatic.com` use `SteamAuthentication` and `PreferApprovedRelay`. Other destinations must pass the application's existing authorized-login host policy and use `ChannelAuthentication` with `DirectOnly`; this keeps the shared web authorization surface usable if a Steam page was opened first. Other hosts receive 403 before a tunnel is opened.
- CONNECT hands the raw stream to `IDirectedTransport`; WebView2 establishes and validates the official destination TLS connection end to end. There is no local certificate, TLS inspection, OS proxy/DNS/hosts change, driver, administrator requirement, or copied SteamTools implementation.
- Channel requests, the Steam WebView bridge, and GitHub update/download service now share `DirectedTransport.Shared`, so one explicitly approved relay configuration can cover Steam and the exact GitHub update asset targets. SteamTools research and GPL boundary remain in `STEP-HANDOFF.md`.
- Relay failure is surfaced as a generic 502 to the browser while the transport classifies the error and performs its approved direct fallback. Cancellation is propagated; it does not initiate a second download or credential flow. In diagnostic runs the bridge refuses external tunnels.

## What is still needed for real acceleration

No relay operator or endpoint, authentication format, privacy/retention terms, cost, or authorized traffic capacity has been approved. The shared transport therefore starts with no relay and uses direct TLS. The relay interface can be configured in memory, but the product has no user-approved endpoint/configuration to instantiate; this work does not claim Steam or GitHub acceleration is active. Do not enter relay secrets in source, command-line arguments, logs, or this document. The user must supply a non-secret endpoint/protocol and enter credentials only through an approved secure setting before real node tests.

The server-side recipient and DNS policy cannot be validated without that node. Real Steam QR/web/register/use, GitHub update metadata/assets, TLS trust, relay failure/recovery, byte-for-byte downloads and product signature validation remain pending. The 21 real login entry matrix remains pending; offline protocol coverage is not a real account pass.

## Verification

| Check | Result |
|---|---|
| `SteamWebViewConnectProxyTests` local protocol suite | 11/11 passed: Basic challenge, exact endpoint/realm credentials, TLS byte relay, official host boundary, non-Steam approved login hosts direct-only, wrong credentials, duplicate headers, wrong port, sanitized transport failure. |
| x64 `Jinnangdai.Tests` | 827 passed, 2 skipped for missing non-production signing material, 0 failed. |
| x64 Debug and Release Shell build with `F:/VisualStudio/Enterprise/MSBuild/Current/Bin/MSBuild.exe` | Both passed, 0 warnings, 0 errors. The adjacent `dotnet build` attempt stops at the known absent Windows App SDK PRI task assembly; this is a host/tool selection issue, not a skipped task in the successful VS build. |
| Real credentials / relay / physical desktop / full WebView Steam login | Not run; no account or approved relay endpoint was supplied in the environment. |
