// Servidor estático mínimo para las pruebas E2E: reproduce el try_files del Caddyfile
// ({path} → {path}/index.html → /index.csr.html) sobre dist/frontend/browser, y comprime con gzip
// como su `encode` (las pruebas de rendimiento miden bytes transferidos). Solo para pruebas.
import { createReadStream, existsSync, readFileSync, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join, normalize } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createGzip } from 'node:zlib';

const root = fileURLToPath(new URL('../dist/frontend/browser/', import.meta.url));
const port = Number(process.env.PORT ?? 4300);

// Misma CSP que en producción, leída del Caddyfile: las pruebas fallan si algo la viola.
const caddyfile = readFileSync(new URL('../Caddyfile', import.meta.url), 'utf8');
const csp = caddyfile.match(/Content-Security-Policy "([^"]+)"/)?.[1];
if (!csp) throw new Error('No se encontró la Content-Security-Policy en el Caddyfile');
const types = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript',
  '.css': 'text/css',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.ico': 'image/x-icon',
  '.woff2': 'font/woff2',
  '.webmanifest': 'application/manifest+json',
  '.json': 'application/json',
  '.txt': 'text/plain; charset=utf-8',
};

function resolve(urlPath) {
  const safe = normalize(decodeURIComponent(urlPath)).replace(/^([/\\])+/, '');
  if (safe.startsWith('..')) return null;
  for (const candidate of [join(root, safe), join(root, safe, 'index.html')]) {
    if (existsSync(candidate) && statSync(candidate).isFile()) return candidate;
  }
  return join(root, 'index.csr.html');
}

createServer((req, res) => {
  const file = resolve(new URL(req.url ?? '/', 'http://localhost').pathname);
  if (!file) {
    res.writeHead(400).end();
    return;
  }
  const type = types[extname(file)] ?? 'application/octet-stream';
  const compressible = /^(text\/|application\/(json|manifest)|image\/svg)/.test(type);
  const gzip = compressible && /\bgzip\b/.test(String(req.headers['accept-encoding'] ?? ''));
  res.writeHead(200, {
    'Content-Type': type,
    'Content-Security-Policy': csp,
    Vary: 'Accept-Encoding',
    ...(gzip ? { 'Content-Encoding': 'gzip' } : {}),
  });
  const body = createReadStream(file);
  if (gzip) body.pipe(createGzip()).pipe(res);
  else body.pipe(res);
}).listen(port, () => console.log(`E2E static server on http://localhost:${port}`));
