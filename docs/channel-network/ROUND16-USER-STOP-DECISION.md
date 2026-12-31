# Round 16: user scope decision and current Steam page observation

Date: 2026-12-11
Branch: `kettu/edesktopjinnangmiaojijinnangmiaoj`
Parent: `59ccb377986b1cca159eb3195c6c871f2074110f`

## User decision

The user asked to stop further development of Steam acceleration and GitHub update acceleration, saying the current state is good enough. This handoff records that scope decision. It does not add an acceleration provider, broaden routing, change the existing relay boundary, or claim that the acceleration acceptance matrix is complete.

The user has prohibited connecting to v2rayN. The current app list included a `v2rayN` process, but this round did not inspect its configuration/listener or connect to it. The prior PowerShell page probe has an indeterminate route because it did not explicitly bypass the Windows system proxy; it was not repeated, and this record makes no claim that it did or did not traverse v2rayN. No system proxy, DNS, hosts, certificate, or privilege settings were changed.

## Product WebView observation

An isolated x64 Release client previously opened the official Steam login page in the product WebView after the exact stylesheet/script and image hosts were added. The captured screen showed the Steam branding, background, and login form styled and visible. Capture id: `capture_5d37f7eeb2f54228bb13881d2532d926_0000000000000000`.

The same isolated client recorded the Steam route as `Direct` and a Steam API response with HTTP 200. These observations support that the anonymous login page rendered in that client on that run. They do not prove a Steam QR was obtained, authorization completed, a user session worked, a relay was used, or acceleration succeeded. No credentials, QR contents, cookies, tokens, or authorization codes were inspected or recorded. No Watt listener was available when the user was asked, so relay-dependent behavior remains unverified.

## CONNECT loopback boundary

Code review of `SteamWebViewConnectProxy` and `DirectedTransport` confirms that the bridge binds an ephemeral IPv4 loopback port, accepts only exact allowlisted hosts on port 443, limits the request header to 8 KiB and concurrent connections to 24, and uses a five-second CONNECT header deadline. It forwards destination TLS bytes without terminating TLS. Direct sockets explicitly disable system proxy use.

The bridge does not authenticate the connecting local process. A same-machine process that discovers the ephemeral port could attempt CONNECT requests to the permitted hosts and consume the application's network path/resources. The exact host and port restrictions limit its scope but do not provide process isolation. This local-process boundary has not been tested in a production installation. Per the user's stop decision, this round documents the residual risk without adding an unvalidated mechanism.

## Verification carried forward

- The last reviewed code commit is `51b1dbaf40395198384a1eaf8581b3c64e2e8722`. Its Release suite had 903 C# tests: 901 passed, 0 failed, and 2 signing-dependent tests skipped for unavailable trusted non-production signing material. Visual Studio MSBuild 18.10.1 x64 Shell Release Rebuild and the TypeScript/Vite production build succeeded. These are carried-forward results, not rerun in this documentation-only round.
- Current read-only byte and SHA-256 checks match both `src-csharp/Jinnangdai.Resources/Payload` files to `csharp-components.lock.json`.
- Current Kettu app enumeration no longer showed the isolated client, so the product screenshot was not recaptured in this round. No external request was made.
- `git diff --check` is run after this handoff is written.

## Acceptance status that remains pending

- The 21 login entry points and their six live lifecycle outcomes remain unverified: 126 real result cells are pending. Offline fixtures and the previously reported WeGame WeChat scan do not fill those cells.
- Steam QR creation, registration, web sign-in, authorization return, post-login use, session restore/refresh/logout, expiry and recovery remain unverified. The product-page screenshot is a render observation only.
- There is no approved/available Watt relay. Steam relay use, fallback, and network recovery are therefore pending; no unapproved public node is substituted.
- GitHub product-update download integrity, fallback, network recovery and trusted-signature closure remain pending. A prior public checksum comparison is not end-to-end product evidence.
- Two tests still require trusted non-production signing material. The missing signing closure is not represented as passed.
- A-owned production startup/window/cache/Release resource checks and U-owned native settings, Splash, DPI, physical keyboard, and complete UI checks remain assigned to those branches.

This round made no product-source change, performed no build or network probe, and did not modify a formal install output.

## Subsequent user acceptance decision

After this handoff, the user explicitly confirmed that the current Steam acceleration and GitHub update acceleration logic may be considered passed and that development should stop. Record the current logic as **passed by user acceptance** and do not continue expanding its implementation. This decision accepts the delivered behavior and scope; it does not retroactively create live test evidence for the 21-entry lifecycle matrix, Steam authorization/session flows, relay fallback/network recovery, or GitHub product update/signature closure. Those remain unobserved where test prerequisites were absent.
