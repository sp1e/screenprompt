import http from 'node:http';
import { readFile, realpath, lstat } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const scriptPath = fileURLToPath(import.meta.url);
export const PRODUCT_FILES = Object.freeze(['index.html', 'styles.css', 'app.mjs', 'lib/domain.mjs', 'lib/storage.mjs', 'lib/media.mjs', 'lib/capture.mjs', 'lib/annotations.mjs', 'lib/export.mjs', 'lib/review.mjs', 'lib/zip.mjs', 'fonts/Barlow-Regular.woff2', 'fonts/Barlow-SemiBold.woff2', 'fonts/Barlow-Bold.woff2', 'fonts/BigShouldersText-SemiBold.woff2', 'fonts/BigShouldersText-Bold.woff2', 'fonts/OFL-Barlow.txt', 'fonts/OFL-BigShoulders.txt']);
const mime = { '.html': 'text/html; charset=utf-8', '.css': 'text/css; charset=utf-8', '.mjs': 'text/javascript; charset=utf-8', '.woff2': 'font/woff2', '.txt': 'text/plain; charset=utf-8' };
const headers = { 'Content-Security-Policy': "default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; connect-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; object-src 'none'", 'Permissions-Policy': 'camera=(), geolocation=(), display-capture=(self), microphone=(self)', 'X-Content-Type-Options': 'nosniff', 'Referrer-Policy': 'no-referrer', 'Cache-Control': 'no-store', 'Cross-Origin-Opener-Policy': 'same-origin' };
export function createWebServer({ webRoot = path.resolve(path.dirname(scriptPath), '../web'), port = 0, host = '127.0.0.1' } = {}) {
  if (host !== '127.0.0.1') throw new Error('Servern får bara bindas till 127.0.0.1.');
  const root = path.resolve(webRoot);
  const server = http.createServer(async (req, res) => {
    Object.entries(headers).forEach(([k, v]) => res.setHeader(k, v));
    const reject = (code, message) => { res.writeHead(code, { 'Content-Type': 'text/plain; charset=utf-8' }); res.end(message); };
    if (!['GET', 'HEAD'].includes(req.method)) { res.setHeader('Allow', 'GET, HEAD'); return reject(405, 'Metoden stöds inte.'); }
    const expected = `127.0.0.1:${server.address().port}`;
    if (req.headers.host !== expected) return reject(403, 'Fel värd.');
    if (req.headers.origin && req.headers.origin !== `http://${expected}`) return reject(403, 'Fel ursprung.');
    let decoded;
    try { decoded = decodeURIComponent((req.url ?? '').split('?')[0]); } catch { return reject(400, 'Ogiltig sökväg.'); }
    if (decoded === '/__screenprompt_health') { res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' }); return res.end(JSON.stringify({ application: 'ScreenPrompt-Web', version: 1, webRoot: root, processId: process.pid })); }
    if (decoded === '/') decoded = '/index.html';
    const relative = decoded.slice(1);
    if (!decoded.startsWith('/') || decoded.includes('\\') || !PRODUCT_FILES.includes(relative)) return reject(404, 'Filen finns inte.');
    try {
      if ((await lstat(root)).isSymbolicLink()) return reject(403, 'Länkar serveras inte.');
      const target = path.join(root, relative), canonicalRoot = await realpath(root);
      let cursor = root; for (const part of relative.split('/')) { cursor = path.join(cursor, part); if ((await lstat(cursor)).isSymbolicLink()) return reject(403, 'Länkar serveras inte.'); }
      const canonical = await realpath(target); if (!canonical.startsWith(canonicalRoot + path.sep)) return reject(403, 'Otillåten sökväg.');
      const bytes = await readFile(canonical); res.writeHead(200, { 'Content-Type': mime[path.extname(relative)], 'Content-Length': bytes.length }); res.end(req.method === 'HEAD' ? undefined : bytes);
    } catch { reject(404, 'Filen finns inte.'); }
  });
  server.start = () => new Promise((resolve, reject) => { server.once('error', reject); server.listen(port, host, () => { server.removeListener('error', reject); resolve(server); }); });
  return server;
}
if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(scriptPath)) {
  const argv = process.argv.slice(2), take = flag => { const i = argv.indexOf(flag); return i >= 0 ? argv[i + 1] : undefined; };
  const port = Number(take('--port') ?? 42730); if (!Number.isInteger(port) || port < 0 || port > 65535) throw new Error('Ogiltig port.');
  const server = createWebServer({ webRoot: take('--web-root'), port }); await server.start(); process.stdout.write(`ScreenPrompt http://127.0.0.1:${server.address().port}\n`);
}
