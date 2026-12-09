# McpPilotUI v0.3.1

Portable manager for the local MCP server (`antigravity-gemini-mcp`) and
Cloudflare Tunnel — start and stop both from one window. Avalonia .NET 10,
win-x64, self-contained single-file exe (~47 MB), One Dark style with
IoskeleyMono, no WebView2, no install.

## What is new in v0.3.1

Fixes from the first Windows test (9 bug reports):

1. White line above the header is gone (window background now matches the header).
2. Setup Wizard downloads now show file name, size, percent, download speed and ETA per tool.
3. No personal defaults: a fresh install starts with an empty domain, tunnel name and allowed roots (generic placeholders only). Existing `settings.json` keeps its values.
4. Folder picker buttons on every path field (Setup + Settings) — no manual typing needed.
5. Named Tunnel and Quick Tunnel show different fields: Named shows Domain + Tunnel name; Quick hides them.
6. Setup Test only tests: it starts MCP for the `/health` check and stops it right after ("start it from the Dashboard"). Log lists auto-scroll to the newest line.
7. Tunnel follows the Wizard domain: the Dashboard URL is derived from the saved settings, so changing the domain updates the Dashboard immediately.
8. Tunnel 503 root cause fixed: `tunnel create` no longer reports success when the credentials file is missing — the step verifies the `<uuid>.json` credentials file and the written `config.yml`, and fails honestly with the cloudflared output when they are missing. The Dashboard also warns in plain words when the tunnel runs but MCP is stopped.
9. 15-tool patch root cause fixed: patch anchors are now EOL-tolerant, so a Windows git clone (CRLF) patches correctly — the server reports 15 tools. The Dashboard also has a "Restart MCP" button.

## Earlier versions

- **v0.3.0** — Visible "Login Cloudflare" button (Dashboard + Wizard) with login status; 15 tools as the default (bundled patch, applied automatically after cloning); truly portable locations (`data\mcp-server`, `data\cloudflared`) with a migrate button for legacy setups; Tools tab with the 15 default tools (locked) and optional extra tools as checkboxes (marked "coming soon").
- **v0.2.0** — Setup Wizard: portable Node.js, cloudflared and PortableGit downloaded into `data\` (never installed system-wide), clone the MCP repo, write `.env`, Named Tunnel help, test Start MCP + `/health`.
- **v0.1.0** — Initial release: start/stop the local MCP server and Cloudflare Tunnel (Named / Quick), prerequisite checks, `.env` editor, log viewer, portable `settings.json`.

## Install (portable)

1. Download `McpPilotUI.exe` from the assets below and put it in any folder (a flash disk or external drive works too).
2. Run it, open the **Setup** tab, and follow the Wizard: it downloads the portable tools into `data\` next to the exe, clones the MCP repo into `data\mcp-server`, applies the 15-tool patch, writes `.env`, helps you log in to Cloudflare and create the tunnel, then tests `/health`.
3. Use the **Dashboard** to Start/Stop/Restart MCP and the tunnel. The app never installs anything system-wide and never changes the system PATH.

## Notes

- The MCP server and tunnel keep running if you close McpPilotUI — stop them from the Dashboard first if you want them stopped.
- A full end-to-end run of the Wizard on a fresh Windows PC has not been tested yet; the build is verified (0 warnings, 0 errors) and the 15-tool patch is verified on a CRLF clone.
- Login to Cloudflare is manual (in your browser); the app only waits for `cert.pem`. Your Cloudflare credentials are never stored by the app.
