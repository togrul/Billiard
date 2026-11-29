// The animated avatar pictures and frames (docs/design/kiy-animated/Animasiyali.html) → sprite sheets the game plays.
//   node tools/design/animated.mjs
//     → client/Assets/_Project/Resources/AnimatedArt/<id>.png   32 moments of the item's 2 s loop, 8 a row
//     → client/Assets/_Project/Resources/animated.json          per item: kind, frames, columns, frame rate, the frame's hole
//     → logs/design/animated.png                                the design sheet as a picture
// Every animation on the sheet loops in 2 s; each copy of an item is paused at its own moment of that loop
// (Web Animations: pause, then currentTime), so the sheet is exactly what the browser shows.
import fs from 'node:fs';
import path from 'node:path';
import { launch, cdp, evaluate, FONT_CSS, stop } from './convert.mjs';

const ROOT = path.resolve(import.meta.dirname, '../..');
const SRC = path.join(ROOT, 'docs/design/kiy-animated/Animasiyali.html');
const OUT = path.join(ROOT, 'client/Assets/_Project/Resources/AnimatedArt');
const META = path.join(ROOT, 'client/Assets/_Project/Resources/animated.json');
const PERIOD = 2000, FRAMES = 32, COLS = 8, SCALE = 2;
const AVATAR = 96, FRAME = 128, HOLE = 88;

fs.mkdirSync(OUT, { recursive: true });
fs.mkdirSync(path.join(ROOT, 'logs/design'), { recursive: true });
const html = fs.readFileSync(SRC, 'utf8')
  .replace(/<link href="https:\/\/fonts[^>]*>/g, '')
  .replace('</head>', `<style>${FONT_CSS()}</style></head>`);
const tmp = path.join(path.dirname(SRC), '.render-Animasiyali.html');
fs.writeFileSync(tmp, html);

const chrome = await launch();
const c = cdp(chrome.ws);
await c.ready;
const entries = [];
try {
  await c.send('Page.enable');
  await c.send('Emulation.setDeviceMetricsOverride', { width: 1320, height: 1000, deviceScaleFactor: SCALE, mobile: false });
  await c.send('Page.navigate', { url: 'file://' + tmp });
  await c.once('Page.loadEventFired');
  await evaluate(c, 'document.fonts.ready.then(() => true)');

  // the design sheet itself, at a moment where everything is lit
  const full = await evaluate(c, '({ w: document.documentElement.scrollWidth, h: document.documentElement.scrollHeight })');
  await evaluate(c, `(() => { document.getAnimations().forEach(a => { a.pause(); a.currentTime = 700; }); return true; })()`);
  let shot = await c.send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip: { x: 0, y: 0, width: full.w, height: full.h, scale: 1 } });
  fs.writeFileSync(path.join(ROOT, 'logs/design/animated.png'), Buffer.from(shot.data, 'base64'));

  // the sheets: everything else hidden, the page transparent
  await c.send('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } });
  await evaluate(c, `(() => { document.body.style.background = 'transparent'; document.documentElement.style.background = 'transparent';
    document.querySelector('header').style.visibility = 'hidden'; document.querySelector('.layout').style.visibility = 'hidden'; return true; })()`);
  const ids = await evaluate(c, `[...document.querySelectorAll('.it[data-id]')].map(e => e.dataset.id)`);
  for (const id of ids) {
    const kind = id.startsWith('frame_') ? 'frame' : 'avatar';
    const size = kind === 'frame' ? FRAME : AVATAR;
    const rect = await evaluate(c, `(() => {
      const art = document.querySelector('.it[data-id="${id}"] .art');
      const sheet = document.createElement('div'); sheet.id = 'sheet';
      sheet.style.cssText = 'position:absolute;left:0;top:0;display:grid;visibility:visible;grid-template-columns:repeat(${COLS}, ${size}px);grid-auto-rows:${size}px';
      for (let k = 0; k < ${FRAMES}; k++) {
        const cell = document.createElement('div');
        cell.style.cssText = 'position:relative;width:${size}px;height:${size}px;overflow:hidden';
        const x = art.cloneNode(true); x.style.position = 'absolute'; x.style.left = '0'; x.style.top = '0';
        cell.appendChild(x); sheet.appendChild(cell);
      }
      document.body.appendChild(sheet);
      [...sheet.children].forEach((cell, k) => cell.getAnimations({ subtree: true }).forEach(a => { a.pause(); a.currentTime = k * ${PERIOD} / ${FRAMES}; }));
      const r = sheet.getBoundingClientRect(); return { x: r.left + scrollX, y: r.top + scrollY, w: r.width, h: r.height }; })()`);
    await evaluate(c, 'new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(true))))');
    shot = await c.send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip: { x: rect.x, y: rect.y, width: rect.w, height: rect.h, scale: 1 } });
    fs.writeFileSync(path.join(OUT, id + '.png'), Buffer.from(shot.data, 'base64'));
    await evaluate(c, `(() => { document.getElementById('sheet').remove(); return true; })()`);
    entries.push({ id, kind, frames: FRAMES, cols: COLS, fps: FRAMES * 1000 / PERIOD, hole: kind === 'frame' ? HOLE / FRAME : 0 });
    console.log('animated:', id, `${rect.w * SCALE}×${rect.h * SCALE}`);
  }
} finally {
  await stop(chrome, c);
  fs.rmSync(tmp, { force: true });
}
fs.writeFileSync(META, JSON.stringify({ entries }, null, 1) + '\n');
console.log(`${entries.length} animated items → Resources/AnimatedArt, animated.json`);
