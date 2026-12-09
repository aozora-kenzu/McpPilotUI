# McpPilotUI v0.3.2

Professional README and a portable `.zip` release. No app behaviour
changes — the app itself is unchanged from v0.3.1.

## What is new in v0.3.2

- **Professional README** — rewritten with badges (CI, latest release,
  License MIT, .NET 10, Windows, Portable), a Table of Contents, a clear
  Download section, Quick Start, a Features table, Setup Wizard walkthrough,
  Tools, Portable Layout, Configuration, Build from Source, FAQ,
  Contributing, and License. No personal paths or domains anywhere.
- **Portable `.zip` release** — every release now ships two downloads:
  `McpPilotUI.exe` and `McpPilotUI-<version>-windows-x64-portable.zip`.
  The zip contains the exe plus `README.md`, `LICENSE`, and
  `CHANGELOG.md` — never `data/`, `settings.json`, `bin/`, `obj/`, or
  credentials. A `package-portable-zip.bat` script builds the same zip
  locally.
- **Screenshots folder** — `docs/screenshots/` documents the three
  screenshots the README expects (`dashboard.png`, `setup-wizard.png`,
  `tools.png`); add real screenshots there, no placeholders are shipped.

## Earlier versions

- **v0.3.1** — Fixes from the first Windows test (9 bug reports): white
  line above the header removed; download details (file, size, percent,
  speed, ETA); no personal defaults; folder picker on every path field;
  Named vs Quick Tunnel show different fields; Setup Test only tests and
  stops MCP after; tunnel follows the Wizard domain; tunnel 503 root cause
  fixed (credentials file / `config.yml` verification); 15-tool patch
  root cause fixed (CRLF-tolerant anchors); Restart MCP button on the
  Dashboard.
- **v0.3.0** — Visible "Login Cloudflare" button (Dashboard + Wizard) with
  login status; 15 tools as the default (bundled patch, applied
  automatically after cloning); truly portable locations
  (`data\mcp-server`, `data\cloudflared`) with a migrate button for legacy
  setups; Tools tab with the 15 default tools (locked) and optional extra
  tools as checkboxes (marked "coming soon").
- **v0.2.0** — Setup Wizard: portable Node.js, cloudflared and PortableGit
  downloaded into `data\` (never installed system-wide), clone the MCP
  repo, write `.env`, Named Tunnel help, test Start MCP + `/health`.
- **v0.1.0** — Initial release: start/stop the local MCP server and
  Cloudflare Tunnel (Named / Quick), prerequisite checks, `.env` editor,
  log viewer, portable `settings.json`.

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
  `cert.pem`. Your Cloudflare credentials are never stored by the app.
