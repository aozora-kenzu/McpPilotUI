# Changelog — McpPilotUI

## v0.3.5 (2026-12-10)

Dashboard AUTH, Cloudflare settings delete (with API token), Setup scroll fix, and a real login check:

- Dashboard AUTH (always censored): the MCP AUTH secret is now shown on the Dashboard as censored dots, with a Copy AUTH button that copies the full secret to the clipboard. There is no show button, so a screenshot never leaks the secret. The secret is read from the MCP repo's `.state\auth_secret` file, kept only in memory for the copy, never logged and never written to settings.json.
- Delete Cloudflare settings: a new button in Settings (with a confirmation dialog) stops the tunnel first, then deletes `data\cloudflared\config.yml`, tunnel credentials (`*.json`) and `cert.pem` (portable folder only — legacy `%USERPROFILE%\.cloudflared` is never touched). With a Cloudflare API token + Account ID + Zone ID in Settings it also deletes the tunnel in Cloudflare Zero Trust (`DELETE /accounts/{account_id}/cfd_tunnel/{tunnel_id}`) and the DNS record for the domain (`DELETE /zones/{zone_id}/dns_records/{record_id}`), logging each step. Without a token it only deletes local files and warns that the tunnel and DNS record must also be deleted in the Cloudflare dashboard — otherwise the next tunnel with the same name may route to the old tunnel (Cloudflare Error 1033).
- Cloudflare API token: optional fields in Settings (API Token, Account ID, Zone ID), stored only in settings.json next to the exe, shown masked, never logged, and only sent to `api.cloudflare.com` when Delete Cloudflare settings is pressed. How to create the token is documented in README.md: Cloudflare Dashboard &gt; My Profile &gt; API Tokens &gt; Create Token &gt; Custom token, permissions Account / Cloudflare Tunnel / Edit, Zone / DNS / Edit, Zone / Zone / Read, Account Resources Include / All accounts, Zone Resources Include / Specific zone / your domain. The token can be revoked anytime in Cloudflare.
- Setup Wizard scroll fix: only the log area at the bottom auto-scrolls now. The old code used `ListBox.ScrollIntoView`, which bubbles a BringIntoView request to the outer page ScrollViewer, so every button press yanked the whole Setup page. The log now scrolls only its own internal ScrollViewer (and only sticks to the bottom when the user is already near the bottom, so reading old lines is never yanked away).
- Check login status actually checks: the Dashboard and Setup Wizard buttons now run `cloudflared tunnel list` and report whether Cloudflare accepted the certificate and how many tunnels the account has. The old version only checked that `cert.pem` exists, so it said "logged in" even with a stale/expired certificate and looked like it did nothing.
- Stop Tunnel fix (v0.3.4) is used by the delete flow: the tunnel is stopped and verified before any files are deleted.
- Single-instance: opening McpPilotUI twice no longer opens a second window. A named mutex (`McpPilotUI-SingleInstance`) blocks the second launch and brings the existing window forward instead (best effort — Windows can refuse the foreground switch, in which case the existing window flashes in the taskbar and no duplicate opens). A duplicate Dashboard could have started a second MCP server / tunnel on the same port.
- System tray: a tray icon (the app icon) with a menu — Show, Start MCP, Stop MCP, Start Tunnel, Stop Tunnel, Exit — and double-click to show. Closing the window now minimizes to the tray instead of exiting (MCP and Tunnel keep running), with a "Minimized to tray" toast the first time per session. Settings has two checkboxes: "Show tray icon" and "Minimize to tray when closing the window" (both on by default). If the tray icon is off, closing the window exits the app as before. Tray Exit and self-update restart really quit.
- Run on Windows startup: a Settings checkbox creates a Run registry entry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run\McpPilotUI`) pointing at the current exe path, applied immediately on Save. The checkbox reflects the registry on startup (not just settings.json), and if the portable folder was moved, the entry is updated to the new exe path on the next start. Unchecking removes the entry.

## v0.3.4 (2026-12-09)

Named Tunnel route-dns fix — the domain could end up routed to the wrong (old) tunnel:

- Route DNS by tunnel ID, not by name: `CreateTunnelAsync` now runs `tunnel route dns "<tunnel-id>" "<domain>"` using the ID parsed from `tunnel create`. Previously it routed by name even though the new ID was already known, so with a duplicate tunnel name in the Cloudflare account the domain was routed to the oldest tunnel and `/health` answered Cloudflare Error 1033 while the new tunnel was actually connected.
- Routed-ID verification: after `route dns`, the tunnel ID in cloudflared's output is compared with the created/reused tunnel ID. A mismatch now FAILS with a clear error naming both IDs and telling the user to delete the duplicate tunnels in Cloudflare Zero Trust, instead of claiming success.
- Duplicate-name detection in `GetTunnelIdFromListAsync`: when several tunnels share a name, the newest one (by `created_at`) wins; when no creation date is available the lookup returns null instead of silently returning the first (oldest) match.
- `config.yml` now writes `tunnel: <tunnel-id>` when the ID is known, so a later `tunnel run` cannot resolve a duplicate name to the wrong tunnel.
- `ValidateConfig` now optionally verifies the expected domain, tunnel ID, credentials-file name (`<tunnel-id>.json`), and ingress port — a config pointing at the wrong tunnel/domain/port now fails validation instead of only failing later as Error 1033.
- Stop Tunnel actually stops cloudflared now: `ManagedProcess.Stop()` kills the whole process tree, waits up to 5 s (with one retry) for the real exit, and returns whether the process is really gone. Previously it dropped its process handle first, swallowed every Kill error, and returned immediately — so a failed kill left cloudflared running in the background while the app claimed "stopped", and the next Start spawned a duplicate. `StopTunnelAsync` now only reports "stopped" after verification, sweeps for stray cloudflared processes running the app's own exe when the kill fails, and warns clearly if one is still alive. `StartTunnelAsync` also cleans up a stray cloudflared from an earlier session before starting, so closing the app window (which leaves the tunnel running by design) can no longer accumulate duplicate tunnels.

## v0.3.3 (2026-12-09)

Stability, thread-safety, and polish fixes from code review:

- Thread-safe logging: `MainViewModel.AppendLog` and `SetupViewModel.Log` now dispatch collection mutations to the Avalonia UI thread, and `PortableTools.RunCommandAsync` synchronizes stdout/stderr writes with a lock.
- Deadlock & timeout fixes: `StandardOutput` and `StandardError` are now read concurrently (`Task.WhenAll`) in `PortableTools.GetVersionAsync` and `ToolPatchService.ApplyPatchAsync`; timed-out child processes in `RunCommandAsync` are now killed (`entireProcessTree: true`).
- Non-blocking portable migration: `MigrateToPortable` now runs asynchronously on a background thread (`Task.Run`) so copying a large repo never freezes the UI.
- Process lifecycle race fix: `ManagedProcess.Exited` now verifies the exiting process reference before firing, preventing a stale exit event from overwriting state during `RestartMcp`. Stopping/exiting MCP or Tunnel also updates the Dashboard warning and URL immediately.
- Setup Wizard download UI: `DownloadItem.FileName` is now an observable property so file names update live during downloads; download `CancellationTokenSource` is properly disposed after completion or cancellation.
- Portable Node.js extraction: `EnsureNodeAsync` now copies extracted directories recursively (including `node_modules`) instead of only top-level files.
- CLI quoting & port validation: paths, tunnel names, and domains passed to `git` and `cloudflared` are now quoted; MCP port inputs bind to validated strings (`1–65535`) instead of raw `int` bindings.
- Quick Tunnel `/health` fix: **Open /health** now opens the active Quick Tunnel `/health` URL instead of a stale Named Tunnel `PublicUrl`.
- Dynamic version & cleanup: About page and HTTP `User-Agent` now read the version from assembly metadata; removed unused `ProcessService.CheckToolAsync` and duplicate `GetVersionAsync`; aligned `tools\apply-15-tool-patch.mjs` casing in `McpPilotUI.csproj`.
- Frameless header & sidebar UI fixes: fixed the Minimize icon collapsing to a 1px dot (`Stretch="None"` on 10×10 window button paths), removed the 1px light line above the header using `ExtendClientAreaToDecorationsHint="True"` + Windows DWM dark border/caption color (`#21252b`), fixed the sidebar active indicator bar so only the active tab is highlighted, and added window state restoration (remembers Maximized/Normal state, size, and position in `settings.json` with off-screen monitor validation).
- Redesigned About page & portable self-update: added app icon header with version badge, structured metadata table with clickable links (no underline) and App/Data folder shortcuts, GitHub/Telegram action buttons, built-in **Check App Update** + **Update & Restart** via GitHub Releases (downloads the new portable `.exe`, swaps the running executable safely after exit, and relaunches automatically), and automatic silent update check on startup with a **New** badge on the **About** sidebar tab, toast notification, and dismissible **Dashboard** update banner.
- Optional tools implemented (`tools/apply-optional-tools-patch.mjs`): all 6 optional tools (`download_file`, `zip_directory`, `unzip_file`, `sqlite_query`, `http_request`, `git_commit`) are now bundled as a reversible, zero-dependency patch. Selecting or unselecting tools on the **Tools** tab and clicking **Save & Apply optional tools** injects or removes them cleanly in `src/tools.mjs` with backup (`src/tools.mjs.opt.bak`) and `node --check` verification.
- Documentation: added the app icon and real UI screenshots (`dashboard.png`, `setup-wizard.png`, `tools.png`) to `README.md`.

## v0.3.2 (2026-12-09)

- Professional README: rewritten with badges (CI, latest release, License MIT, .NET 10, Windows, Portable), Table of Contents, a clear Download section, Quick Start, a Features table, Setup Wizard walkthrough, Tools, Portable Layout, Configuration, Build from Source, FAQ, Contributing, and License. No personal paths or domains anywhere.
- Portable `.zip` release: every release now ships two downloads — `McpPilotUI.exe` and `McpPilotUI-<version>-windows-x64-portable.zip`. The zip contains the exe plus `README.md`, `LICENSE`, and `CHANGELOG.md` — never `data/`, `settings.json`, `bin/`, `obj/`, or credentials. A `package-portable-zip.bat` script builds the same zip locally.
- Screenshots folder: `docs/screenshots/` documents the three screenshots the README expects (`dashboard.png`, `setup-wizard.png`, `tools.png`); add real screenshots there, no placeholders are shipped.
- No app behaviour changes — the app itself is unchanged from v0.3.1.

## v0.3.1 (2026-12-09)

Fixes from the first Windows test (9 bug reports):

1. White line above the header: the outer window border is gone and the
   window background now matches the header color, so no light line can
   appear above the header.
2. Download details: the Setup Wizard now shows per-tool file name,
   total/downloaded size, percent, download speed and ETA — not just a
   bare progress %.
3. No personal defaults: fresh installs start with empty domain, tunnel
   name and allowed roots (generic placeholders in the UI instead, e.g.
   `your-domain.example`). Personal paths/URLs were removed from the
   code, UI text, README and defaults. Existing settings.json files
   keep their values.
4. Folder picker buttons (folder icon) on every path field: Setup repo
   folder and ALLOWED_ROOTS, Settings repo folder and ALLOWED_ROOTS —
   the picked folder fills the field, no manual typing needed.
5. Named vs Quick Tunnel show different fields: Named shows Domain +
   Tunnel name (+ the Named Tunnel step); Quick hides them and shows
   only a note that a trycloudflare.com URL is generated on start.
   Switching the radio updates the fields and the saved values at once.
6. Setup Test only tests: it starts MCP for the /health check and
   stops it right after, with the note "start it from the Dashboard".
   MCP can only be started from the Dashboard. Log lists (Setup test
   log and Log page) now auto-scroll to the newest line.
7. Tunnel follows the Wizard domain: the Dashboard URL is always
   derived from the saved settings (domain / tunnel name / port), so
   changing the domain in the Wizard or Settings updates the Dashboard
   and the tunnel URL immediately, without restarting the app.
8. Tunnel 503 root cause fixed: `tunnel create` + `tunnel route dns`
   no longer report success when the credentials file is missing —
   the step now verifies the `<uuid>.json` credentials file and the
   written `config.yml` (credentials-file must exist, ingress hostname
   must match the domain, service must be
   `http://127.0.0.1:<port>`), and fails honestly with the cloudflared
   output + a Retry hint when they are missing. The credentials lookup
   no longer matches on a "TunnelName" field (cloudflared credentials
   files do not have one) — it matches by tunnel ID from the create /
   route output or `tunnel list`, then by the newest credentials file.
   The Dashboard "Cloudflared config" check is green only when
   config.yml + credentials both exist, and the Dashboard shows a
   plain-words warning when the tunnel runs but MCP is stopped
   (the 503 case) instead of a raw 503 in the browser.
9. 15-tool patch root cause fixed: a Windows git clone checks files
   out with CRLF line endings, but the patch anchors used plain `\n`,
   so the patch failed with "tool-list anchor not found" and the
   server stayed at 10 tools. All patch anchors are now EOL-tolerant
   (regex with `\r?\n`); verified on a CRLF clone: 15 tools,
   `node --check` clean, `/health` reports 15 tools, re-running the
   patch changes nothing. Dashboard also has a "Restart MCP" button
   (stop + start again).

## v0.3.0 (2026-12-09)

- Login Cloudflare button is now visible on the Dashboard (and in the
  Setup Wizard) with a logged-in / not-logged-in status (cert.pem check,
  portable first, legacy second). Login still happens in the browser;
  credentials are never stored. The certificate is saved to
  `data\cloudflared\cert.pem` when possible.
- 15 tools are now the default: the patch is bundled in the exe
  (`Tools/apply-15-tool-patch.mjs`, embedded resource) and applied
  automatically after cloning in the Setup Wizard — no external patch
  file needed. Idempotent, backs up `src/*.mjs` to `*.bak`, verifies
  with `node --check`, restores on failure. New "Tools" tab lists the
  15 default tools (locked, checked) with live availability from
  `src/tools.mjs`, plus optional extra tools as checkboxes (saved to
  `settings.json`; honestly marked "Coming soon — needs an extra patch",
  not implemented in the server yet). The patch can be re-applied from
  the Tools tab.
- Truly portable: new installs default to `data\mcp-server` for the repo
  and `data\cloudflared\config.yml` (+ cert.pem + credentials) for the
  tunnel — everything follows the exe to a flash disk or external drive.
  All paths are built from `AppContext.BaseDirectory`. Settings has a
  Location card: Portable vs Legacy, with a "Migrate to portable" button
  that copies the repo + cloudflared files into `data\` (legacy folders
  are kept, not deleted). Existing settings keep their old absolute
  paths until the user switches.
- Tunnel commands now pass `--config` for the portable/legacy config;
  `tunnel create` writes `config.yml` pointing at the portable
  credentials file (copied from the legacy folder when needed).

## v0.2.0 (2026-12-09)

- Setup Wizard (new "Setup" tab): from zero to a working local MCP.
- Portable tools in `data\` next to the exe — Node.js, cloudflared,
  PortableGit — downloaded only when missing, verified with `--version`,
  never installed system-wide, never changes the system PATH, no winget.
- Wizard steps: check/download tools, clone the MCP repo with portable
  git, write `.env` (ALLOWED_ROOTS, PUBLIC_BASE_URL, PORT), Named Tunnel
  help (manual Cloudflare login in the browser, then tunnel create +
  route DNS), test Start MCP + `/health`.
- Dashboard now prefers the portable node/cloudflared from `data\`
  when present, falling back to PATH.
- Patch 15-tool step is offered only if a patch script is found; the
  wizard never forces it.

## v0.1.0 (2026-12-09)

- Initial release.
- Portable Avalonia .NET 10 single-file exe, One Dark zed.dev style, IoskeleyMono.
- Start / stop the local MCP server (`node src/server.mjs`, port 8787) with `/health` check.
- Start / stop Cloudflare Tunnel: Named Tunnel (your domain) and Quick Tunnel.
- Prerequisite check: Node.js, cloudflared, git, MCP repo folder, `src/server.mjs`, `.env`, cloudflared config.
- Simple `.env` editor (ALLOWED_ROOTS, PUBLIC_BASE_URL, PORT) — other lines preserved.
- Log viewer for MCP and tunnel output, in-app toasts, copy URL, open `/health` in browser.
- Portable config: `settings.json` lives next to the exe, never in AppData.
- No WebView2.



