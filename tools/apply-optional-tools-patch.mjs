// apply-optional-tools-patch.mjs — bundled optional tools patch for antigravity-gemini-mcp.
// Run: node apply-optional-tools-patch.mjs <repoPath> <comma-separated-tool-names>
//   * Supported optional tools (zero external npm dependencies):
//       download_file, zip_directory, unzip_file, sqlite_query, http_request, git_commit
//   * Idempotent & reversible: strips any previous optional-tools block and
//     injects only the requested tools (empty list removes all optional tools).
//   * Safe: backs up src/tools.mjs to src/tools.mjs.opt.bak, verifies with
//     `node --check`, and restores the backup on syntax error.
//   * Prints one JSON line: { ok, changed, enabledTools, toolsCount, detail }

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const repoPath = process.argv[2];
const rawList = process.argv[3] ?? '';

if (!repoPath || !fs.existsSync(path.join(repoPath, 'src', 'tools.mjs'))) {
  console.log(JSON.stringify({
    ok: false,
    changed: false,
    enabledTools: [],
    toolsCount: 0,
    detail: 'Not an MCP repo: src/tools.mjs not found in ' + (repoPath || '(empty)'),
  }));
  process.exit(0);
}

const VALID_TOOLS = [
  'download_file',
  'zip_directory',
  'unzip_file',
  'sqlite_query',
  'http_request',
  'git_commit',
];

const requested = [...new Set(
  rawList
    .split(',')
    .map((s) => s.trim())
    .filter((s) => VALID_TOOLS.includes(s))
)];

const HANDLER_MAP = {
  download_file: `async function toolDownloadFile(args) {
  const url = String(args.url ?? '').trim();
  if (!/^https?:\\/\\//i.test(url)) throw new Error('Only http:// and https:// URLs are allowed');
  const destPath = resolveSafePath(args.path);
  const maxBytes = 50 * 1024 * 1024;
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 60_000);
  try {
    const res = await fetch(url, { signal: controller.signal, redirect: 'follow' });
    if (!res.ok) throw new Error('HTTP ' + res.status + ' ' + res.statusText);
    const buf = Buffer.from(await res.arrayBuffer());
    if (buf.length > maxBytes) throw new Error('File exceeds 50 MB limit (' + buf.length + ' bytes)');
    fs.mkdirSync(path.dirname(destPath), { recursive: true });
    fs.writeFileSync(destPath, buf);
    return okJson({ downloaded: destPath, url, bytes: buf.length, contentType: res.headers.get('content-type') || '' });
  } finally {
    clearTimeout(timer);
  }
}`,

  zip_directory: `async function toolZipDirectory(args) {
  const srcDir = resolveSafePath(args.source_path);
  const destZip = resolveSafePath(args.destination_zip);
  if (!destZip.toLowerCase().endsWith('.zip')) throw new Error('destination_zip must end with .zip');
  const stat = fs.statSync(srcDir);
  if (!stat.isDirectory()) throw new Error('Not a directory: ' + srcDir);
  fs.mkdirSync(path.dirname(destZip), { recursive: true });
  const { spawnSync } = await import('node:child_process');
  if (process.platform === 'win32') {
    const r = spawnSync('powershell', [
      '-NoProfile', '-NonInteractive', '-Command',
      'Compress-Archive -LiteralPath $env:MCP_ZIP_SRC -DestinationPath $env:MCP_ZIP_DST -Force',
    ], {
      encoding: 'utf8',
      timeout: 120_000,
      env: { ...process.env, MCP_ZIP_SRC: srcDir, MCP_ZIP_DST: destZip },
    });
    if (r.status !== 0) throw new Error('Compress-Archive failed: ' + (r.stderr || r.stdout || 'unknown error').trim());
  } else {
    const r = spawnSync('zip', ['-r', destZip, '.'], { cwd: srcDir, encoding: 'utf8', timeout: 120_000 });
    if (r.status !== 0) throw new Error('zip failed: ' + (r.stderr || r.stdout || 'unknown error').trim());
  }
  const size = fs.statSync(destZip).size;
  return okJson({ archived: srcDir, zip: destZip, bytes: size });
}`,

  unzip_file: `async function toolUnzipFile(args) {
  const zipPath = resolveSafePath(args.zip_path);
  const destDir = resolveSafePath(args.destination_dir);
  const stat = fs.statSync(zipPath);
  if (!stat.isFile()) throw new Error('Not a file: ' + zipPath);
  fs.mkdirSync(destDir, { recursive: true });
  const { spawnSync } = await import('node:child_process');
  if (process.platform === 'win32') {
    const r = spawnSync('powershell', [
      '-NoProfile', '-NonInteractive', '-Command',
      'Expand-Archive -LiteralPath $env:MCP_ZIP_SRC -DestinationPath $env:MCP_ZIP_DST -Force',
    ], {
      encoding: 'utf8',
      timeout: 120_000,
      env: { ...process.env, MCP_ZIP_SRC: zipPath, MCP_ZIP_DST: destDir },
    });
    if (r.status !== 0) throw new Error('Expand-Archive failed: ' + (r.stderr || r.stdout || 'unknown error').trim());
  } else {
    const r = spawnSync('unzip', ['-o', zipPath, '-d', destDir], { encoding: 'utf8', timeout: 120_000 });
    if (r.status !== 0) throw new Error('unzip failed: ' + (r.stderr || r.stdout || 'unknown error').trim());
  }
  return okJson({ extracted: zipPath, destination: destDir });
}`,

  sqlite_query: `async function toolSqliteQuery(args) {
  const dbPath = resolveSafePath(args.db_path);
  const sql = String(args.query ?? '').trim();
  const maxRows = Math.min(Math.max(Number(args.max_rows ?? 200), 1), 1000);
  if (!sql) throw new Error('query is required');
  if (!/^(SELECT|PRAGMA|EXPLAIN|WITH)\\b/i.test(sql)) {
    throw new Error('Only read-only queries (SELECT, PRAGMA, EXPLAIN, WITH) are allowed');
  }
  if (/\\b(INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|ATTACH|DETACH|VACUUM|REPLACE|REINDEX)\\b/i.test(sql)) {
    throw new Error('Write/DDL statements are not permitted in sqlite_query');
  }
  let DatabaseSync;
  try {
    ({ DatabaseSync } = await import('node:sqlite'));
  } catch {
    throw new Error('Built-in node:sqlite requires Node.js 22.5+');
  }
  const db = new DatabaseSync(dbPath, { readOnly: true });
  try {
    const stmt = db.prepare(sql);
    const rows = stmt.all();
    const truncated = rows.length > maxRows;
    return okJson({ db: dbPath, rowCount: rows.length, truncated, rows: truncated ? rows.slice(0, maxRows) : rows });
  } finally {
    db.close();
  }
}`,

  http_request: `async function toolHttpRequest(args) {
  const url = String(args.url ?? '').trim();
  if (!/^https?:\\/\\//i.test(url)) throw new Error('Only http:// and https:// URLs are allowed');
  const method = String(args.method ?? 'GET').toUpperCase();
  const timeoutMs = Math.min(Math.max(Number(args.timeout_ms ?? 15000), 1000), 60000);
  const maxBodyChars = 65536;
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const init = { method, signal: controller.signal, redirect: 'follow' };
    if (args.headers && typeof args.headers === 'object') init.headers = args.headers;
    if (args.body !== undefined && method !== 'GET' && method !== 'HEAD') {
      init.body = typeof args.body === 'string' ? args.body : JSON.stringify(args.body);
    }
    const res = await fetch(url, init);
    const rawBody = await res.text();
    const truncated = rawBody.length > maxBodyChars;
    const headersObj = {};
    res.headers.forEach((v, k) => { headersObj[k] = v; });
    return okJson({
      url: res.url,
      status: res.status,
      statusText: res.statusText,
      headers: headersObj,
      truncated,
      body: truncated ? rawBody.slice(0, maxBodyChars) : rawBody,
    });
  } finally {
    clearTimeout(timer);
  }
}`,

  git_commit: `async function toolGitCommit(args) {
  const projectPath = resolveSafePath(args.project_path);
  const message = String(args.message ?? '').trim();
  if (!message) throw new Error('Commit message is required');
  const { spawnSync } = await import('node:child_process');
  const files = Array.isArray(args.files) ? args.files.map((f) => String(f)).filter(Boolean) : [];
  if (files.length > 0) {
    const addRes = spawnSync('git', ['add', '--', ...files], { cwd: projectPath, encoding: 'utf8', timeout: 60_000 });
    if (addRes.status !== 0) throw new Error('git add failed: ' + (addRes.stderr || addRes.stdout || '').trim());
  } else if (args.stage_all !== false) {
    const addRes = spawnSync('git', ['add', '-A'], { cwd: projectPath, encoding: 'utf8', timeout: 60_000 });
    if (addRes.status !== 0) throw new Error('git add -A failed: ' + (addRes.stderr || addRes.stdout || '').trim());
  }
  const commitRes = spawnSync('git', ['commit', '-m', message], { cwd: projectPath, encoding: 'utf8', timeout: 60_000 });
  if (commitRes.status !== 0) {
    throw new Error('git commit failed: ' + (commitRes.stderr || commitRes.stdout || '').trim());
  }
  return okJson({ projectPath, message, output: (commitRes.stdout || '').trim() });
}`,
};

const ENTRY_MAP = {
  download_file: `  {
    name: 'download_file',
    description: 'Download a file from an http/https URL into a path inside ALLOWED_ROOTS (max 50 MB).',
    inputSchema: {
      type: 'object',
      properties: {
        url: { type: 'string', description: 'Source http:// or https:// URL' },
        path: { type: 'string', description: 'Destination file path inside ALLOWED_ROOTS' },
      },
      required: ['url', 'path'],
      additionalProperties: false,
    },
    handler: toolDownloadFile,
  },`,

  zip_directory: `  {
    name: 'zip_directory',
    description: 'Archive a folder inside ALLOWED_ROOTS into a .zip file.',
    inputSchema: {
      type: 'object',
      properties: {
        source_path: { type: 'string', description: 'Directory path to archive inside ALLOWED_ROOTS' },
        destination_zip: { type: 'string', description: 'Output .zip file path inside ALLOWED_ROOTS' },
      },
      required: ['source_path', 'destination_zip'],
      additionalProperties: false,
    },
    handler: toolZipDirectory,
  },`,

  unzip_file: `  {
    name: 'unzip_file',
    description: 'Extract a .zip archive into a directory inside ALLOWED_ROOTS.',
    inputSchema: {
      type: 'object',
      properties: {
        zip_path: { type: 'string', description: 'Path to .zip file inside ALLOWED_ROOTS' },
        destination_dir: { type: 'string', description: 'Destination directory inside ALLOWED_ROOTS' },
      },
      required: ['zip_path', 'destination_dir'],
      additionalProperties: false,
    },
    handler: toolUnzipFile,
  },`,

  sqlite_query: `  {
    name: 'sqlite_query',
    description: 'Run a read-only SQL query (SELECT/PRAGMA/EXPLAIN/WITH) on a .db or .sqlite file inside ALLOWED_ROOTS.',
    inputSchema: {
      type: 'object',
      properties: {
        db_path: { type: 'string', description: 'Path to SQLite database inside ALLOWED_ROOTS' },
        query: { type: 'string', description: 'Read-only SQL query to execute' },
        max_rows: { type: 'integer', description: 'Maximum rows to return (default 200, max 1000)' },
      },
      required: ['db_path', 'query'],
      additionalProperties: false,
    },
    handler: toolSqliteQuery,
  },`,

  http_request: `  {
    name: 'http_request',
    description: 'Send an HTTP/HTTPS request and return status, headers, and response body.',
    inputSchema: {
      type: 'object',
      properties: {
        url: { type: 'string', description: 'Target http:// or https:// URL' },
        method: { type: 'string', description: 'HTTP method (default GET)' },
        headers: { type: 'object', description: 'Optional request headers map' },
        body: { type: 'string', description: 'Optional request body for POST/PUT/PATCH' },
        timeout_ms: { type: 'integer', description: 'Timeout in milliseconds (default 15000, max 60000)' },
      },
      required: ['url'],
      additionalProperties: false,
    },
    handler: toolHttpRequest,
  },`,

  git_commit: `  {
    name: 'git_commit',
    description: 'Stage and commit changes in a Git repository inside ALLOWED_ROOTS.',
    inputSchema: {
      type: 'object',
      properties: {
        project_path: { type: 'string', description: 'Git repository path inside ALLOWED_ROOTS' },
        message: { type: 'string', description: 'Commit message' },
        files: { type: 'array', items: { type: 'string' }, description: 'Optional list of specific files to stage' },
        stage_all: { type: 'boolean', description: 'Stage all changes with git add -A when files is empty (default true)' },
      },
      required: ['project_path', 'message'],
      additionalProperties: false,
    },
    handler: toolGitCommit,
  },`,
};

const toolsPath = path.join(repoPath, 'src', 'tools.mjs');
const originalSrc = fs.readFileSync(toolsPath, 'utf8');
const eol = originalSrc.includes('\r\n') ? '\r\n' : '\n';
const toEol = (s) => s.replace(/\r?\n/g, eol);

const H_START = '// === MCP_PILOT_OPTIONAL_HANDLERS_START ===';
const H_END = '// === MCP_PILOT_OPTIONAL_HANDLERS_END ===';
const E_START = '  // === MCP_PILOT_OPTIONAL_ENTRIES_START ===';
const E_END = '  // === MCP_PILOT_OPTIONAL_ENTRIES_END ===';

// Strip any previous optional blocks cleanly.
const stripBlock = (src, startMarker, endMarker) => {
  const esc = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const re = new RegExp(`(\\r?\\n)?${esc(startMarker)}[\\s\\S]*?${esc(endMarker)}(\\r?\\n)?`, 'g');
  return src.replace(re, eol);
};

let updated = stripBlock(originalSrc, H_START, H_END);
updated = stripBlock(updated, E_START, E_END);

if (requested.length > 0) {
  const handlersBlock = toEol(
    `${H_START}\n${requested.map((t) => HANDLER_MAP[t]).join('\n\n')}\n${H_END}\n`
  );
  const entriesBlock = toEol(
    `${E_START}\n${requested.map((t) => ENTRY_MAP[t]).join('\n\n')}\n${E_END}\n`
  );

  const toolsAnchorRe = /(\r?\n)export const TOOLS = \[/;
  if (!toolsAnchorRe.test(updated)) {
    console.log(JSON.stringify({
      ok: false,
      changed: false,
      enabledTools: [],
      toolsCount: 0,
      detail: 'Cannot patch optional tools: anchor "export const TOOLS" not found in src/tools.mjs.',
    }));
    process.exit(0);
  }
  updated = updated.replace(toolsAnchorRe, '$1' + handlersBlock + 'export const TOOLS = [');

  const entriesAnchorRe = /^  \{\r?\n    name: 'list_antigravity_sessions',/m;
  if (entriesAnchorRe.test(updated)) {
    updated = updated.replace(entriesAnchorRe, (m) => entriesBlock + m);
  } else {
    const fallbackRe = /\r?\n\];(\r?\n)+export const TOOL_MAP/;
    if (!fallbackRe.test(updated)) {
      console.log(JSON.stringify({
        ok: false,
        changed: false,
        enabledTools: [],
        toolsCount: 0,
        detail: 'Cannot patch optional tools: tool-list anchor not found in src/tools.mjs.',
      }));
      process.exit(0);
    }
    updated = updated.replace(fallbackRe, (m) => {
      const tail = m.slice(m.indexOf('export const TOOL_MAP'));
      return eol + entriesBlock + '];' + eol + eol + tail;
    });
  }
}

if (updated === originalSrc) {
  const count = (originalSrc.match(/name:\s*'[a-z_]+'/g) || []).length;
  console.log(JSON.stringify({
    ok: true,
    changed: false,
    enabledTools: requested,
    toolsCount: count,
    detail: requested.length === 0
      ? 'No optional tools enabled. Nothing changed (' + count + ' tools in src/tools.mjs).'
      : 'Optional tools already up to date (' + requested.join(', ') + '). Tools in src/tools.mjs: ' + count + '.',
  }));
  process.exit(0);
}

fs.copyFileSync(toolsPath, toolsPath + '.opt.bak');
fs.writeFileSync(toolsPath, updated, 'utf8');

const check = spawnSync(process.execPath, ['--check', toolsPath], { encoding: 'utf8' });
if (check.status !== 0) {
  fs.copyFileSync(toolsPath + '.opt.bak', toolsPath);
  console.log(JSON.stringify({
    ok: false,
    changed: false,
    enabledTools: [],
    toolsCount: 0,
    detail: 'Optional tools patch failed syntax check, original restored: ' + (check.stderr || check.stdout || 'node --check failed').trim(),
  }));
  process.exit(0);
}

const finalCount = (fs.readFileSync(toolsPath, 'utf8').match(/name:\s*'[a-z_]+'/g) || []).length;
console.log(JSON.stringify({
  ok: true,
  changed: true,
  enabledTools: requested,
  toolsCount: finalCount,
  detail: requested.length === 0
    ? 'All optional tools removed from src/tools.mjs. Tools in server: ' + finalCount + '.'
    : 'Optional tools applied (' + requested.join(', ') + '). Tools in src/tools.mjs: ' + finalCount + '.',
}));
