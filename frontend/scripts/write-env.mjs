import { writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

const rawUrl = (process.env.API_BASE_URL || '').trim().replace(/\/+$/, '');
const target = resolve('public/env.js');

const content = `window.__STREAMCLIP_CONFIG__ = ${JSON.stringify({ apiBaseUrl: rawUrl }, null, 2)};\n`;
writeFileSync(target, content, 'utf8');
console.log(`Generated ${target} with apiBaseUrl="${rawUrl}"`);
