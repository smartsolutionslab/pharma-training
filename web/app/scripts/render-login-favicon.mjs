// Renders the Keycloak login theme's favicon.ico (#502) from the app's logo, public/favicon.svg, at 16, 32 and 48 px with
// Playwright's Chromium, and packs the three PNGs into one .ico (PNG entries, which every current browser reads).
// Run it from web/app after the logo changes: node scripts/render-login-favicon.mjs
import { Buffer } from 'node:buffer';
import { readFileSync, writeFileSync } from 'node:fs';
import process from 'node:process';
import { chromium } from '@playwright/test';

const source = 'public/favicon.svg';
const target = '../../src/AppHost/keycloak/themes/pharma-training/login/resources/img/favicon.ico';
const sizes = [16, 32, 48];

const svg = readFileSync(source, 'utf8');
const browser = await chromium.launch();
const images = [];
try {
  const page = await browser.newPage();
  for (const size of sizes) {
    await page.setViewportSize({ width: size, height: size });
    const sized = svg.replace('<svg ', `<svg width="${size}" height="${size}" style="display:block" `);
    await page.setContent(`<html><body style="margin:0;background:transparent">${sized}</body></html>`);
    const data = await page.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: size, height: size } });
    images.push({ size, data });
  }
} finally {
  await browser.close();
}

// ICONDIR (reserved, type 1 = icon, count), then one 16-byte ICONDIRENTRY per image, then the images.
const header = Buffer.alloc(6);
header.writeUInt16LE(0, 0);
header.writeUInt16LE(1, 2);
header.writeUInt16LE(images.length, 4);
let offset = header.length + 16 * images.length;
const entries = images.map(({ size, data }) => {
  const entry = Buffer.alloc(16);
  entry.writeUInt8(size, 0);
  entry.writeUInt8(size, 1);
  entry.writeUInt16LE(1, 4); // colour planes
  entry.writeUInt16LE(32, 6); // bits per pixel
  entry.writeUInt32LE(data.length, 8);
  entry.writeUInt32LE(offset, 12);
  offset += data.length;
  return entry;
});
writeFileSync(target, Buffer.concat([header, ...entries, ...images.map(({ data }) => data)]));
process.stdout.write(
  `Wrote ${target}: ${images.map(({ size, data }) => `${size} px (${data.length} bytes)`).join(', ')}.\n`,
);
