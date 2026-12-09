# McpPilotUI v0.3.5

Dashboard AUTH (always censored), a Delete Cloudflare settings button that can also delete the tunnel and DNS record in Cloudflare via an API token, a Setup Wizard scroll fix, and a login check that actually checks.

## What is new in v0.3.5

- **Dashboard AUTH** — the MCP AUTH secret is shown on the Dashboard as the first 5 and last 5 characters with the middle censored, with a **Copy AUTH** button that copies the full secret to the clipboard. There is no show button, so a screenshot never leaks the middle of the secret. The secret is read from the MCP repo's `.state\auth_secret` file, kept only in memory for the copy, never logged and never written to `settings.json`.
- **Single-instance** — opening McpPilotUI twice no longer opens a second window; the second launch brings the existing window forward instead.
- **System tray** — a tray icon with Show / Start MCP / Stop MCP / Start Tunnel / Stop Tunnel / Exit. Closing the window minimizes to the tray (MCP and Tunnel keep running), with a toast the first time. Settings has "Show tray icon" and "Minimize to tray when closing the window" checkboxes (both on by default).
- **Run on Windows startup** — a Settings checkbox creates a Run registry entry pointing at this exe (updated automatically if you move the app folder). Uncheck to remove it.
- **Delete Cloudflare settings** — a new button in Settings (with a confirmation dialog) stops the tunnel first, then deletes `data\cloudflared\config.yml`, tunnel credentials (`*.json`) and `cert.pem` (portable folder only — legacy `%USERPROFILE%\.cloudflared` is never touched). With a Cloudflare API token + Account ID + Zone ID in Settings it also deletes the tunnel in Cloudflare Zero Trust and the DNS record for your domain via `api.cloudflare.com`, logging each step. Without a token it only deletes local files and warns that the tunnel and DNS record must also be deleted in the Cloudflare dashboard — otherwise the next tunnel with the same name may route to the old tunnel (Cloudflare Error 1033).
- **Cloudflare API token** — optional fields in Settings (API Token, Account ID, Zone ID), stored only in `settings.json` next to the exe, shown masked, never logged, and only sent to `api.cloudflare.com` when Delete Cloudflare settings is pressed. How to create the token: Cloudflare Dashboard > My Profile > API Tokens > Create Token > Custom token, permissions Account / Cloudflare Tunnel / Edit, Zone / DNS / Edit, Zone / Zone / Read, Account Resources Include / All accounts, Zone Resources Include / Specific zone / your domain. The token can be revoked anytime in Cloudflare.
- **Setup Wizard scroll fix** — only the log area at the bottom auto-scrolls now. Previously every button press yanked the whole Setup page, because `ListBox.ScrollIntoView` bubbles a BringIntoView request to the outer page ScrollViewer. The log now scrolls only its own internal ScrollViewer, and only sticks to the bottom when you are already near the bottom.
- **Check login status actually checks** — the Dashboard and Setup Wizard buttons now run `cloudflared tunnel list` and report whether Cloudflare accepted the certificate and how many tunnels the account has. Previously they only checked that `cert.pem` exists, so they said "logged in" even with a stale/expired certificate.

## Earlier versions

- **v0.3.4** — Route DNS by tunnel ID (not name), routed-ID verification, duplicate tunnel names resolve to the newest, `config.yml` writes `tunnel: <tunnel-id>`, stricter `ValidateConfig`, and Stop Tunnel actually stops cloudflared (waits for the real exit, sweeps strays).
- **v0.3.3** — Stability/thread-safety fixes, About self-update, 6 optional tools implemented, window restore, Quick Tunnel `/health` fix, real screenshots.
- **v0.3.2** — Professional README and a portable `.zip` release.
- **v0.3.1** — Fixes from the first Windows test (9 bug reports).
- **v0.3.0** — Visible "Login Cloudflare" button, 15 tools as the default, truly portable locations with a migrate button.
- **v0.2.0** — Setup Wizard with portable tools, clone, `.env`, Named Tunnel help, test.
- **v0.1.0** — Initial release: start/stop the local MCP server and Cloudflare Tunnel, prerequisite checks, `.env` editor, log viewer, portable `settings.json`.

## Install (portable)

**First install (recommended):** download
`McpPilotUI-<version>-windows-x64-portable.zip` from the assets below,
extract it anywhere (a flash disk or external drive works too), and run
`McpPilotUI.exe`.

**Exe only:** download `McpPilotUI.exe` and put it in any folder.

Then open the **Setup** tab and follow the Wizard: it downloads the
portable tools into `data\` next to the exe, clones the MCP repo into
`data\mcp-server`, applies the 15-tool patch, writes `.env`, helps you log
in to Cloudflare and create the tunnel, then tests `/health`. Use the
**Dashboard** to Start/Stop/Restart MCP and the tunnel. The app never
installs anything system-wide and never changes the system PATH.

## Notes

- The MCP server and tunnel keep running if you close McpPilotUI — stop
  them from the Dashboard first if you want them stopped.
- A full end-to-end run of the Wizard on a fresh Windows PC has not been
  tested yet; the build is verified (0 warnings, 0 errors) and the 15-tool
  patch is verified on a CRLF clone.
- Login to Cloudflare is manual (in your browser); the app only waits for
  `cert.pem` to appear. The API token is optional and only used by the
  Delete Cloudflare settings button.
- Self-update (About page) cannot check a private GitHub repo — the
  releases API returns 404 without a token. It works once the repo is
  public.

