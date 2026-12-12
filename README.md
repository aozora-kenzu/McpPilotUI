<div align="center">

<img src="Assets/app-icon.png" alt="McpPilotUI Logo" width="96" height="96" />

<h1>McpPilotUI (v0.3.5)</h1>

<p><strong>Portable Windows Manager for a Local MCP Server &amp; Cloudflare Tunnel</strong><br />
Built with <strong>.NET 10</strong> + <strong>Avalonia UI 12.2</strong> &middot; Zero Edge / WebView2 Overhead &middot; Styled with One Dark UI &amp; Ioskeley Mono</p>

<p>
  <a href="https://github.com/aozora-kenzu/McpPilotUI/actions/workflows/ci.yml"><img src="https://badges.botsec.dev/github/actions/workflow/status/aozora-kenzu/McpPilotUI/ci.yml?logo=githubactions&amp;logoColor=white" alt="CI" /></a>
  <a href="https://github.com/aozora-kenzu/McpPilotUI/actions/workflows/release.yml"><img src="https://badges.botsec.dev/github/actions/workflow/status/aozora-kenzu/McpPilotUI/release.yml?logo=githubactions&amp;label=release&amp;logoColor=white" alt="Release build" /></a>
  <a href="https://github.com/aozora-kenzu/McpPilotUI/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/McpPilotUI?logo=github&amp;logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/McpPilotUI/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/McpPilotUI?logo=github&amp;logoColor=white" alt="Last commit" /></a>
</p>

<p>
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/McpPilotUI?logo=github&amp;logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/McpPilotUI/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/McpPilotUI/total?logo=github&amp;logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
  <img src="https://badges.botsec.dev/badge/.NET-10-512BD4?logo=dotnet&amp;logoColor=white" alt=".NET 10" />
  <img src="https://badges.botsec.dev/badge/Avalonia-12.2-3fb950?logo=avaloniaui&amp;logoColor=white" alt="Avalonia 12.2" />
</p>

<p>
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&amp;logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&amp;logoColor=white" alt="Email" /></a>
  <a href="https://botsec.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&amp;logoColor=white" alt="Website" /></a>
</p>

<br />

<img src="docs/screenshots/dashboard.png" alt="McpPilotUI Main Workspace" width="900" />

</div>

---

## Overview

**McpPilotUI** is a portable Windows manager for a local MCP server (`antigravity-gemini-mcp`) and a Cloudflare Tunnel — start, stop, and monitor both from one window. No install, no system-wide changes, no WebView2.

It takes a fresh Windows PC from zero to a working MCP behind your own domain with a guided Setup Wizard, using only portable tools stored next to the app.

---

## Screenshots

### Dashboard
![Dashboard](docs/screenshots/dashboard.png)

### Setup Wizard
![Setup Wizard](docs/screenshots/setup-wizard.png)

### Tools
![Tools](docs/screenshots/tools.png)

---

## Highlights

| Area | What you get |
| --- | --- |
| **MCP Server** | Start / Stop / Restart `node src/server.mjs` (port 8787), live status, `/health` check with tool count and `ALLOWED_ROOTS` |
| **Cloudflare Tunnel** | Start / Stop a Named Tunnel (your own domain) or a Quick Tunnel (a new `trycloudflare.com` URL on every start) |
| **Cloudflare Login** | A visible **Login Cloudflare** button on the Dashboard and in the Setup Wizard, with a logged-in / not-logged-in status. Login happens in your browser; the app only waits for `cert.pem`. Credentials are never stored |
| **Setup Wizard** | From zero to a working MCP: portable tools, repo clone, 15-tool patch, `.env`, tunnel, and a `/health` test — see [Setup Wizard](#setup-wizard) |
| **Tools (15 by default)** | The Tools tab lists the 15 default tools (locked, checked) with live availability read from `src/tools.mjs`, plus optional extra tools as checkboxes (marked "coming soon" until they have a patch) |
| **Prerequisites** | Checks Node.js, cloudflared, git, the MCP repo folder, `src/server.mjs`, `.env`, the cloudflared config, and the Cloudflare login |
| **Settings** | Repo path, tunnel name, public URL, and port, saved to `settings.json` next to the exe. A Location card switches between Portable (`data\`) and Legacy locations, with a migrate button |
| **`.env` editor** | Edit `ALLOWED_ROOTS`, `PUBLIC_BASE_URL`, and `PORT` in the MCP repo `.env`. Other lines (including comments) are preserved. Restart MCP to apply |
| **Log viewer** | MCP and tunnel output in one place, auto-scrolling to the newest line |
| **System tray &amp; startup** | Single-instance only (a second launch brings the existing window forward instead of opening a duplicate), a system tray icon (Show / Start MCP / Stop MCP / Start Tunnel / Stop Tunnel / Exit, double-click to show), minimize-to-tray on close, and an optional **Run on Windows startup** checkbox in Settings |
| **Copy URL / Open `/health`** | One click to copy the MCP URL or open `/health` in the browser |
| **Style** | One Dark theme, IoskeleyMono font, frameless custom header, hand-drawn vector icons, animated buttons, in-app toasts |

---

## Setup Wizard

The **Setup** tab walks a fresh Windows PC through five steps:

1. **Portable tools** — checks `data\` next to the exe, then downloads only what is missing: Node.js portable into `data\node`, cloudflared into `data\cloudflared`, and PortableGit into `data\git`. Each download shows file name, size, percent, speed, and ETA, and every tool is verified with `--version`. Nothing is installed system-wide.
2. **Repo folder** — clones the MCP repo with the portable git into `data\mcp-server` by default (changeable with the folder button). Right after cloning, the bundled 15-tool patch is applied automatically (idempotent — it does nothing when the tools are already there).
3. **`.env`** — writes `ALLOWED_ROOTS`, `PUBLIC_BASE_URL`, and `PORT` from the domain, roots, and port you enter, and saves them to `settings.json`. Named Tunnel and Quick Tunnel show different fields: Named asks for a domain and tunnel name; Quick needs neither.
4. **Named Tunnel** — the **Log in to Cloudflare** button opens your browser (`cloudflared tunnel login` with the portable config; the app only waits for `cert.pem`, saved to `data\cloudflared\cert.pem`), then `tunnel create` + `tunnel route dns`. The credentials file and the written `config.yml` are verified before the step reports success — a missing credentials file fails the step with a clear error instead of claiming "created". Skip this step for Quick Tunnel.
5. **Test** — starts the MCP server with the portable node and checks `/health` (status, tool count, allowed roots). The test starts MCP only for the check and stops it right after — start MCP for real from the Dashboard.

---

## Tools

The MCP server ships with 10 tools upstream. McpPilotUI bundles a patch (`tools/apply-15-tool-patch.mjs`, embedded in the exe) that adds 5 more — `write_file`, `edit_file`, `delete_file`, `delete_directory`, and `create_directory` — plus `AGENTS.md` auto-load, for **15 tools by default**.

The patch is applied automatically after cloning in the Setup Wizard and can be re-applied from the **Tools** tab. It is idempotent, backs up `src/*.mjs` to `*.bak` first, and verifies the result with `node --check`. The Tools tab also lets you enable or remove 6 optional extra tools (`download_file`, `zip_directory`, `unzip_file`, `sqlite_query`, `http_request`, `git_commit`) via the bundled `tools/apply-optional-tools-patch.mjs` patch — zero external npm dependencies, backed up to `src/tools.mjs.opt.bak`, and verified with `node --check`. Restart MCP after applying to load them.

---

## Portable Setup & Directory Layout

Get the latest release from the [**Releases**](https://github.com/aozora-kenzu/McpPilotUI/releases/latest) page. Two downloads are provided for every release:

| File | What it is | When to use it |
| --- | --- | --- |
| `McpPilotUI.exe` (~47 MB) | Portable single-file app, self-contained | You already have the app folder, or you just want the exe |
| `McpPilotUI-<version>-windows-x64-portable.zip` | The exe plus `README.md`, `LICENSE`, and `CHANGELOG.md` | First install — extract anywhere and run |

**System requirements:** Windows 10 or 11 (64-bit). No .NET runtime to install — the exe is self-contained. An internet connection is needed the first time the Setup Wizard downloads the portable tools.

### Quick Start

1. Download `McpPilotUI-<version>-windows-x64-portable.zip` from [Releases](https://github.com/aozora-kenzu/McpPilotUI/releases/latest) and extract it anywhere — a flash disk or external drive works too.
2. Run `McpPilotUI.exe` and open the **Setup** tab.
3. Follow the Setup Wizard: it downloads the portable tools, clones the MCP repo, applies the 15-tool patch, writes `.env`, and helps you log in to Cloudflare and create your tunnel.
4. Open the **Dashboard** and press **Start MCP**, then **Start Tunnel**.
5. Open `/health` from the Dashboard to confirm the server answers — it should report 15 tools.

That is it. The app never installs anything system-wide and never changes the system `PATH`.

Everything the app needs lives next to the exe. Copy the exe and the `data\` folder to a flash disk or external drive and everything follows it:

```text
McpPilotUI.exe
settings.json            # created on first run, next to the exe
data\
  node\                  # node.exe (portable Node.js 22)
  cloudflared\           # cloudflared-windows-amd64.exe, config.yml, cert.pem, <uuid>.json
  git\                   # PortableGit (bin\git.exe)
  mcp-server\            # the cloned MCP repo (src/server.mjs, .env, .state\auth_secret)
  downloads\             # temporary downloads, deleted after extracting
```

The Dashboard prefers these portable tools: Start MCP uses `data\node\node.exe` and Start Tunnel uses `data\cloudflared\cloudflared-windows-amd64.exe` when they exist, falling back to `node` / `cloudflared` from `PATH` otherwise.

### Configuration

A fresh install ships with **no personal defaults**: the domain, tunnel name, and allowed roots start empty, and the UI shows generic placeholders (`your-domain.example`, `e.g. mcp-local`, `e.g. C:\projects\my-app`). Type your own in the Setup Wizard.

| Setting | Default (new install) |
| --- | --- |
| MCP repo | `<exe>\data\mcp-server` |
| Cloudflare config | `<exe>\data\cloudflared\config.yml` |
| MCP port | `8787` |
| Named Tunnel | Your tunnel name (e.g. `mcp-local`) |
| Public URL | Your domain (e.g. `https://your-domain.example`) |
| Allowed roots | Your project folder, picked with the folder button |
| Tools | 15 by default (10 upstream + 5 from the bundled patch) |

Legacy locations (an MCP repo elsewhere on disk and a cloudflared config in your user profile) still work: an existing `settings.json` keeps its paths, and Settings has a Location card to switch back or to migrate (copy) everything into `data\`. Legacy folders are never deleted by the app.

### Cloudflare API Token

Optional — only needed if you want the **Delete Cloudflare settings** button (Settings) to also delete the tunnel in Cloudflare Zero Trust and the DNS record for your domain. Without a token the button only deletes the local files in `data\cloudflared`, and you must delete the tunnel and DNS record in the Cloudflare dashboard yourself.

#### How to create the token

1. Open the [Cloudflare Dashboard](https://dash.cloudflare.com) and go to **My Profile > API Tokens > Create Token**.
2. Choose **Create Custom Token**.
3. Set these permissions:
   - **Account | Cloudflare Tunnel | Edit**
   - **Zone | DNS | Edit**
   - **Zone | Zone | Read**
4. **Account Resources:** Include / All accounts (or your account).
5. **Zone Resources:** Include / Specific zone / your domain (e.g. `myzone.id`).
6. Click **Continue to summary > Create Token**, copy the token, and paste it into **Settings > Cloudflare API token** in McpPilotUI, together with your **Account ID** (Dashboard, right sidebar) and **Zone ID** (domain overview page, right sidebar). Then press **Save settings**.

The token is stored only in `settings.json` next to the exe, is shown masked in the app, is never written to logs, and is only sent to `api.cloudflare.com` when you press **Delete Cloudflare settings**. It can be revoked anytime in Cloudflare under **My Profile > API Tokens**.

---

## Build, Test & Publish from Source

### Prerequisites

- Windows 10 / 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

### Quick Build (`build.bat`)

```bat
build.bat
```

Output: `dist\McpPilotUI.exe` (portable single file, ~47 MB). Copy the exe anywhere; `settings.json` is created next to it on first run.

### Manual Commands

To make the portable zip locally (the same contents the Release workflow attaches):

```powershell
.\package-portable-zip.bat
```

It publishes the exe, then zips `McpPilotUI.exe`, `README.md`, `LICENSE`, and `CHANGELOG.md` into `dist\McpPilotUI-<version>-windows-x64-portable.zip`. The zip never contains `data\`, `settings.json`, `bin\`, `obj\`, or credentials.

### CI & Automated Releases

- **CI** (`.github/workflows/ci.yml`) builds the project on every push and pull request to `main` on `windows-latest` with the .NET 10 SDK.
- **Release** (`.github/workflows/release.yml`) runs when a tag like `v0.3.2` is pushed: it publishes the win-x64 single-file exe, builds the portable `.zip`, and attaches **both** `McpPilotUI.exe` and `McpPilotUI-<version>-windows-x64-portable.zip` to the GitHub Release, with the release notes taken from the matching section of `CHANGELOG.md`.
- The workflow files under `.github/workflows/` cannot be pushed by the Muse GitHub App (no Workflows permission) — add them from a PC with git access, then tag and push (see [CHANGELOG.md](CHANGELOG.md)).

---

## Solution Architecture

```text
McpPilotUI/
├── build.bat                    # One-click Release build & portable single-file publish wrapper
├── package-portable-zip.bat     # Builds the portable .zip (exe + README + LICENSE + CHANGELOG)
├── McpPilotUI.csproj            # .NET 10 + Avalonia 12.2 single-file win-x64 project
├── Assets/                      # App icon (.ico/.png) & bundled Ioskeley Mono fonts
├── tools/                       # Bundled MCP patches (15-tool & optional-tools, embedded in the exe)
├── docs/screenshots/            # Application workspace screenshots for documentation
└── .github/workflows/           # Automated CI (ci.yml) & Changelog-synced Release (release.yml)
```

---

## FAQ

**Do I need to install Node.js, git, or cloudflared first?**
No. The Setup Wizard downloads portable versions into `data\` next to the exe. If you already have them installed, the app can fall back to the ones on your `PATH`.

**Where does my Cloudflare login live?**
In `data\cloudflared\cert.pem` (portable mode) after you log in through your browser. Your Cloudflare credentials are never stored by the app.

**The tunnel answers 503. What is wrong?**
The tunnel is up but the MCP server is not — start MCP from the Dashboard first. The Dashboard says this in plain words instead of leaving you with a raw 503.

**I changed `.env` — why did nothing change?**
Changing `.env` needs an MCP restart. Use the **Restart MCP** button on the Dashboard.

**Does closing the app stop MCP and the tunnel?**
No. They are independent processes and keep running. Stop them from the Dashboard first if you want them stopped.

**Can I move the app to another PC or a flash disk?**
Yes. Copy `McpPilotUI.exe` together with the `data\` folder — repo, tunnel config, and portable tools all travel with it.

---

## Contributing

Issues and pull requests are welcome. Please keep changes focused, keep the app portable (no system-wide installs, no hard-coded personal paths), and make sure `dotnet build -c Release` passes with zero warnings before submitting.

---

## Support & Links

- **Developer:** AKZ Team (`aozora@botsec.dev`)
- **Website:** [https://botsec.dev](https://botsec.dev)
- **Telegram:** [@AozoraKZ](https://t.me/AozoraKZ)
- **Repository:** [aozora-kenzu/McpPilotUI](https://github.com/aozora-kenzu/McpPilotUI)
- **Changelog:** [CHANGELOG.md](CHANGELOG.md)

---

## License

MIT — see [LICENSE](LICENSE).
