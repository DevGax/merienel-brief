// Verifica el contraste WCAG 2.x de los tokens de color en tema claro y oscuro.
// Uso: node scripts/check-contrast.mjs  (falla con código 1 si algún par no cumple)
import { readFileSync } from 'node:fs';

const css = readFileSync(new URL('../src/styles/tokens.css', import.meta.url), 'utf8');

function block(selectorRegex) {
  const match = css.match(selectorRegex);
  if (!match) throw new Error(`No se encontró el bloque ${selectorRegex}`);
  const vars = {};
  for (const [, name, value] of match[1].matchAll(/--([\w-]+):\s*(#[0-9a-f]{6})\s*;/gi))
    vars[name] = value;
  return vars;
}

const light = block(/:root\s*\{([\s\S]*?)\n\}/);
const forcedDark = block(/:root\[data-theme='dark'\]\s*\{([\s\S]*?)\n\}/);
const systemDark = block(/:root:not\(\[data-theme='light'\]\)\s*\{([\s\S]*?)\n\s*\}/);
const dark = { ...light, ...forcedDark };

// El tema oscuro está declarado dos veces (preferencia del sistema y forzado): deben coincidir.
const drift = Object.keys({ ...forcedDark, ...systemDark }).filter(
  (k) => forcedDark[k] !== systemDark[k],
);
if (drift.length) {
  console.error(`✗ Los dos bloques del tema oscuro difieren en: ${drift.join(', ')}`);
  process.exit(1);
}

const luminance = (hex) => {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255);
  const lin = (c) => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4);
  return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b);
};
const ratio = (a, b) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
};

const textTokens = ['c-ink', 'c-ink-2', 'c-ink-3', 'c-accent', 'c-ink-blue', 'c-moss', 'c-ochre'];
const categoryTokens = Object.keys(light).filter((k) => k.startsWith('cat-'));
const backgrounds = ['c-paper', 'c-paper-raised'];
const MIN = 4.5;

let failures = 0;
for (const [themeName, theme] of [
  ['claro', light],
  ['oscuro', dark],
]) {
  for (const fg of [...textTokens, ...categoryTokens]) {
    for (const bg of backgrounds) {
      const r = ratio(theme[fg], theme[bg]);
      if (r < MIN) {
        failures++;
        console.error(
          `✗ [${themeName}] --${fg} ${theme[fg]} sobre --${bg} ${theme[bg]}: ${r.toFixed(2)}:1`,
        );
      }
    }
  }
}

const checked = 2 * (textTokens.length + categoryTokens.length) * backgrounds.length;
if (failures) {
  console.error(`${failures} de ${checked} combinaciones no alcanzan ${MIN}:1`);
  process.exit(1);
}
console.log(`✓ ${checked} combinaciones de color cumplen ≥ ${MIN}:1 (WCAG AA texto normal)`);
