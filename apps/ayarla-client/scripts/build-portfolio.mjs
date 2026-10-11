import { spawn } from 'node:child_process';
import { readFile, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

// No API/database calls or .env reads. Only these public settings enter the JS bundle.
const projectRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const require = createRequire(import.meta.url);
const apiValue = process.env.EXPO_PUBLIC_API_URL;
let api;
try { api = new URL(apiValue); } catch { /* Report a configuration error without printing its value. */ }
if (process.env.EXPO_PUBLIC_DEMO_MODE !== 'true' || !api || api.protocol !== 'https:' ||
    api.username || api.password || api.search || api.hash || api.pathname !== '/' || api.port ||
    !/^(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$/i.test(api.hostname) ||
    api.hostname.endsWith('.localhost') || apiValue !== api.origin ||
    process.env.EXPO_PUBLIC_ALLOW_HTTP === 'true') {
  throw new Error('Portfolio build requires EXPO_PUBLIC_DEMO_MODE=true and an exact public HTTPS EXPO_PUBLIC_API_URL origin; HTTP is forbidden.');
}
if (process.argv.length > 3) throw new Error('Usage: node scripts/build-portfolio.mjs [output-directory]');
const output = path.resolve(projectRoot, process.argv[2] ?? 'dist');
const artifacts = path.resolve(projectRoot, '../../artifacts');
if (output !== path.join(projectRoot, 'dist') && !output.startsWith(`${artifacts}${path.sep}`)) {
  throw new Error('Build output must be the client dist directory or a child of the ignored repository artifacts directory.');
}
const child = spawn(process.execPath, [require.resolve('expo/bin/cli'), 'export', '--platform', 'web', '--output-dir', output], {
  cwd: projectRoot,
  stdio: 'inherit',
  env: { ...process.env, EXPO_NO_DOTENV: '1', EXPO_PUBLIC_ALLOW_HTTP: 'false', AYARLA_PORTFOLIO_BUILD: 'true' },
});
const exitCode = await new Promise((resolve, reject) => {
  child.once('error', reject);
  child.once('exit', (code) => resolve(code ?? 1));
});
if (exitCode !== 0) process.exit(exitCode);

// +html.tsx is used by the normal static exporter, not Expo's SPA exporter.
// Apply branding to generated output only; do not replace the source HTML template.
const index = path.join(output, 'index.html');
let html = await readFile(index, 'utf8');
if (!html.includes('</head>') || !html.includes('_expo/static/js/web/')) {
  throw new Error('Unexpected Expo SPA HTML output; refuse to publish it.');
}
html = html.replace(/<html\b[^>]*>/i, '<html lang="tr">')
  .replace(/<link\b(?=[^>]*\brel=["'](?:shortcut )?icon["'])[^>]*>/gi, '')
  .replace('</head>', '<link rel="icon" href="/favicon.ico?v=ayarla-brand-v1" type="image/x-icon" />\n</head>');
await writeFile(index, html);
console.log('Portfolio SPA export complete. No API/database was started or contacted.');
