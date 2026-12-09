# McpPilotUI

Portable manager for the local MCP server (`antigravity-gemini-mcp`) and
Cloudflare Tunnel — start and stop both from one window, no more `.bat`
files scattered around.

- **Portable single exe** — Avalonia .NET 10, win-x64, self-contained.
  No install, no WebView2. Config lives in `settings.json` next to the exe.
- **One Dark (zed.dev) style** with IoskeleyMono, frameless custom header,
  drawn vector window buttons, animated buttons, in-app toasts.

## Features

- **MCP Server** — Start / Stop `node src/server.mjs` (port 8787), live
  status, `/health` check with tool count and `ALLOWED_ROOTS`.
- **Cloudflare Tunnel** — Start / Stop Named Tunnel (your own domain)
  or Quick Tunnel (a new `trycloudflare.com` URL is captured from the
  log on every start). Restart MCP is on the Dashboard too.
- **Login Cloudflare** — A big "Login Cloudflare" button on the Dashboard
  (and in the Setup Wizard) with a visible logged-in / not-logged-in
  status. Login happens in your browser; the app only waits for
  `cert.pem`. Credentials are never stored.
- **Tools (15 by default)** — The "Tools" tab lists the 15 default tools
  (10 upstream + 5 write tools from the bundled patch) and optional
  extra tools you can check. The patch is applied automatically after
  cloning and can be re-applied from the Tools tab.
- **Prerequisites** — Checks Node.js, cloudflared, git, the MCP repo
  folder, `src/server.mjs`, `.env`, the cloudflared config, and the
  Cloudflare login (cert.pem).
- **Settings** — Repo path, tunnel name, public URL, port. Saved to
  `settings.json` next to the exe. Plus a Location card: Portable
  (`data\` next to the exe) vs Legacy (`C:\...`) with a migrate button.
- **.env editor** — Edit `ALLOWED_ROOTS`, `PUBLIC_BASE_URL`, `PORT` in the
  MCP repo `.env`. Other lines (including comments) are preserved.
  Restart MCP to apply.
- **Log viewer** — MCP and tunnel output in one place.
- **Copy URL / Open /health** — One click to copy the MCP URL or open
  `/health` in the browser.

## Setup Wizard (v0.2)

The "Setup" tab walks a fresh Windows PC from zero to a working MCP:

1. **Portable tools** — checks `data\` next to the exe, then downloads only
   what is missing: Node.js portable into `data\node`, cloudflared into
   `data\cloudflared`, PortableGit into `data\git`. Nothing is installed
   system-wide, the system PATH is never changed, no winget/choco.
   Versions are resolved dynamically (Node 22.x index, GitHub releases
   API) with pinned fallbacks. Each tool is verified with `--version`.
2. **Repo folder** — clones the MCP repo with the portable git into
   `data\mcp-server` by default (changeable). Right after cloning, the
   bundled 15-tool patch is applied automatically (idempotent — it does
   nothing when the tools are already there).
3. **.env** — writes ALLOWED_ROOTS, PUBLIC_BASE_URL and PORT from the
   domain / roots / port you type, and saves them to `settings.json`.
4. **Named Tunnel** — the "Log in to Cloudflare" button opens your
   browser (`cloudflared tunnel login` with the portable config; the app
   only waits for cert.pem, saved to `data\cloudflared\cert.pem`),
   then `tunnel create` + `tunnel route dns`. The credentials file and
   the written `config.yml` are verified before the step reports
   success — a missing credentials file fails the step with a clear
   error instead of claiming "created". Skip this step for Quick Tunnel.
5. **Test** — tests the MCP server with the portable node and checks
   `/health` (status, tool count, allowed roots). The test starts MCP
   only for the check and stops it right after — start MCP for real
   from the Dashboard.

Portable folders (created next to the exe — copy the exe + `data\` to a
flash disk or external drive and everything follows it):

```
data\
  node\        - node.exe (portable Node.js 22)
  cloudflared\ - cloudflared-windows-amd64.exe, config.yml, cert.pem, <uuid>.json
  git\         - PortableGit (bin\git.exe / cmd\git.exe)
  mcp-server\  - the cloned MCP repo (src/server.mjs, .env, .state\auth_secret)
  downloads\   - temporary downloads, deleted after extracting
```

The Dashboard also prefers these portable tools: Start MCP uses
`data\node\node.exe` and Start Tunnel uses
`data\cloudflared\cloudflared-windows-amd64.exe` when they exist,
falling back to `node` / `cloudflared` from PATH otherwise.

## Defaults (new installs — everything portable)

No personal domain, tunnel name or project folder is shipped as a
default: a fresh install starts with empty domain / tunnel name /
allowed roots, and the UI shows generic placeholders instead
(`your-domain.example`, `e.g. mcp-local`, `e.g. C:\projects\my-app`).
Type your own in the Setup Wizard.

| Setting | Default |
| --- | --- |
| MCP repo | `<exe>\data\mcp-server` |
| Cloudflare config | `<exe>\data\cloudflared\config.yml` |
| MCP port | `8787` |
| Named Tunnel | (your tunnel name, e.g. `mcp-local`) |
| Public URL | (your domain, e.g. `https://your-domain.example`) |
| Allowed roots | (your project folder, picked with the folder button) |
| Tools | 15 by default (10 upstream + 5 from the bundled patch) |

Legacy locations (`C:\mcp\antigravity-gemini-mcp` and
`%USERPROFILE%\.cloudflared`) still work: an existing `settings.json`
keeps its paths, and Settings has a Location card to switch back or to
migrate (copy) everything into `data\`. Legacy folders are never deleted
by the app.

## Build

Requires .NET 10 SDK.

```bat
build.bat
```

Output: `dist\McpPilotUI.exe` (portable single file, ~47 MB).
Copy the exe anywhere; `settings.json` is created next to it on first run.

## Releases

- CI (`.github/workflows/ci.yml`) builds the project on every push and pull request to `main` on `windows-latest` with the .NET 10 SDK.
- A Release is created automatically when a tag like `v0.3.1` is pushed (`.github/workflows/release.yml`): it publishes the win-x64 single-file exe and attaches `McpPilotUI.exe` to the GitHub Release, with the release notes taken from the matching section of `CHANGELOG.md`.
- The workflow files under `.github/workflows/` cannot be pushed by the Muse GitHub App (no Workflows permission) — add them from a PC with git access, then tag and push (see `RELEASE_NOTES_v0.3.1.md`).

## Notes

- The MCP server and the tunnel keep running if you close McpPilotUI —
  they are independent processes. Stop them from the Dashboard first if
  you want them stopped.
- The tunnel needs the MCP server running first, otherwise it returns 503.
  The Dashboard says so in plain words ("Tunnel is running but MCP is
  stopped") instead of letting you find a raw 503 in the browser.
- Changing `.env` needs an MCP restart to take effect (there is a
  Restart MCP button on the Dashboard).
- The Setup Wizard's Test step only tests: it stops MCP right after the
  /health check. Start MCP from the Dashboard.
- Downloads in the Setup Wizard show file name, size, percent, speed
  and ETA per tool. All log lists auto-scroll to the newest line.
- Fonts (`IoskeleyMono`) and the app icon are generated from local sources
  with the scripts in `tools/` — only the 4 weights the UI needs, subset
  to Latin, so the exe stays small (see `tools/subset_fonts.py`).

## Assets (fonts & icon)

Only what the UI uses is bundled — no full font family, no icon packs:

```bat
python tools\check_env.py
python tools\subset_fonts.py <your-fonts-folder>\IoskeleyMono\IoskeleyMono\Normal\Unhinted
python tools\make_icon.py
```

- `subset_fonts.py` subsets Regular, Medium, SemiBold, Bold from your
  local IoskeleyMono folder into `Assets\Fonts` (~80 KB per weight).
  Other variants (NerdFont, NL, Term, Italic, WOFF2, zips) are not
  bundled.
- `make_icon.py` draws the McpPilotUI app icon (server stack) into
  `Assets\app-icon.png` / `app-icon.ico` with Pillow.
- The in-app icons are hand-drawn vector paths in `Styles\Icons.axaml`
  (same approach as CleanPilotUI), so no SVG files are bundled either.


