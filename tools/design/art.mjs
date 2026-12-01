// Pictures the screens need besides the cosmetics (those come from cosmetics.mjs): league gems, the small balls of
// every ball set on the versus cards, and the interface kit.
//   node tools/design/art.mjs   → client/Assets/_Project/Resources/DesignArt/<item id>.png
import fs from 'node:fs';
import path from 'node:path';
import { launch, cdp, evaluate, FONT_CSS, stop } from './convert.mjs';

const ROOT = path.resolve(import.meta.dirname, '../..');
const CSS = path.join(ROOT, 'docs/design/kiy-design-handoff/reference/html/kiy.css');
const OUT = path.join(ROOT, 'client/Assets/_Project/Resources/DesignArt');
const catalog = JSON.parse(fs.readFileSync(path.join(ROOT, 'shared/config/catalog.json'), 'utf8')).items;
const sets = JSON.parse(fs.readFileSync(path.join(ROOT, 'docs/design/kiy-design-handoff/tokens.json'), 'utf8'));

// the four small balls on the versus cards (design VS: --d:16px): each ball set's first three colours and its 8-ball
const MINI = Object.fromEntries(catalog.filter(i => i.type === 'ball_set').map(i => [i.id,
  [i.palette[0] || '#121214', i.palette[1] || '#E3BC6A', i.palette[2] || '#121214', i.eight || '#121212']]));

function element(item) { return item.html; }

fs.mkdirSync(OUT, { recursive: true });
const chrome = await launch();
const c = cdp(chrome.ws);
await c.ready;
try {
  await c.send('Page.enable');
  await c.send('Emulation.setDeviceMetricsOverride', { width: 600, height: 400, deviceScaleFactor: 3, mobile: true });
  await c.send('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } });
  // league gems: one with the numeral (big cards) and one without (inline next to text), as the design draws them
  const css = fs.readFileSync(CSS, 'utf8');
  const cls = { bronze: 'bronze', silver: 'silver', gold: 'goldl', platinum: 'plat', diamond: 'diam', master: 'master', grandmaster: 'gm' };
  const econ = JSON.parse(fs.readFileSync(path.join(ROOT, 'shared/config/economy.json'), 'utf8'));
  const gems = [];
  for (const l of econ.leagues) {
    const c = css.includes('.lg.' + cls[l.id]) ? cls[l.id] : 'goldl';
    gems.push({ id: 'league.' + l.id, slot: 'gem', html: `<span class="lg ${c}" style="display:block;--w:62px"><b>${l.roman}</b></span>` });
    gems.push({ id: 'league.' + l.id + '.small', slot: 'gem', html: `<span class="lg ${c}" style="display:block;--w:24px"></span>` });
  }
  const minis = [];
  for (const [set, colours] of Object.entries(MINI))
    colours.forEach((c, i) => minis.push({ id: `${set}.mini${i}`, slot: 'mini', html: `<span class="b rel" style="display:block;--d:16px;--c:${c}"></span>` }));
  // the interface kit for screens the design does not have (road, achievements, quests, cup): the design's own
  // components, cut at their exact edges (no outer shadow) so they work as nine-slice backgrounds
  const kit = [
    ['coin', '<span class="coin" style="display:block"></span>'],
    ['chalk', '<span class="chalk" style="display:block;margin:0"></span>'],
    ['btn-gold', '<div class="btn btn-gold" style="width:120px;height:54px;padding:0;box-shadow:inset 0 1px 0 rgba(255,255,255,.75),inset 0 -2px 0 rgba(110,70,15,.45)"></div>'],
    ['btn-line', '<div class="btn btn-line" style="width:120px;height:54px;padding:0"></div>'],
    ['btn-dark', '<div class="btn btn-dark" style="width:120px;height:54px;padding:0;box-shadow:inset 0 1px 0 rgba(255,255,255,.08),inset 0 0 0 1px rgba(255,255,255,.06)"></div>'],
    ['btn-felt', '<div class="btn btn-felt" style="width:120px;height:54px;padding:0;box-shadow:inset 0 1px 0 rgba(255,255,255,.22),inset 0 -2px 0 rgba(0,0,0,.3)"></div>'],
    ['card', '<div class="card" style="width:160px;height:120px;box-shadow:none"></div>'],
    ['card-gold', '<div class="card gold" style="width:160px;height:120px;box-shadow:none"></div>'],
    ['ib', '<div class="ib" style="box-shadow:inset 0 1px 0 rgba(255,255,255,.08),inset 0 0 0 1px rgba(255,255,255,.07)"></div>'],
    ['av-gold', '<div class="av" style="--d:64px;box-shadow:none"><span style="--bg:#1E3A6A"></span></div>'],
    ['av-plain', '<div class="av plain" style="--d:64px;box-shadow:none"><span style="--bg:#2A2A32"></span></div>'],
    ['hex', '<span class="lg goldl" style="display:block;--w:62px"></span>'],
    ['hex-dim', '<span class="lg silver" style="display:block;--w:62px;filter:saturate(.2) brightness(.55)"></span>'],
    // Ayarlar "Rəqib mesajlarını gizlət" (a row the design does not have): a chat bubble struck through, drawn like the
    // design's other settings icons (.ic svg: 15px box, 24 viewBox, stroke 2, round caps, gold #F0CE83); the mask opens
    // a gap in the bubble along the slash. Cut at the 15px box, so it replaces the svg's picture one to one.
    ['ic-chat-off', `<svg viewBox="0 0 24 24" fill="none" stroke="#F0CE83" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" style="display:block;width:15px;height:15px">
      <defs><mask id="gap" maskUnits="userSpaceOnUse" x="0" y="0" width="24" height="24"><rect width="24" height="24" fill="#fff"/><path d="M3 3l18 18" stroke="#000" stroke-width="5"/></mask></defs>
      <path mask="url(#gap)" d="M7 16H6a3 3 0 0 1-3-3V7a3 3 0 0 1 3-3h12a3 3 0 0 1 3 3v6a3 3 0 0 1-3 3h-6l-5 4z"/>
      <path d="M3 3l18 18"/></svg>`],
  ].map(([id, html]) => ({ id: 'kit.' + id, slot: 'kit', html }));
  for (const item of [...gems, ...minis, ...kit]) {
    const html = `<!doctype html><html><head><meta charset="utf-8"><link rel="stylesheet" href="file://${CSS}"><style>${FONT_CSS()}
      html,body{margin:0;background:transparent!important} #art{position:absolute;left:60px;top:60px}</style></head>
      <body><div id="art">${element(item)}</div></body></html>`;
    const tmp = path.join(path.dirname(CSS), `.art.render.html`);
    fs.writeFileSync(tmp, html);
    await c.send('Page.navigate', { url: 'file://' + tmp });
    await c.once('Page.loadEventFired');
    await evaluate(c, 'document.fonts.ready.then(() => true)');
    const r = await evaluate(c, `(() => { const r = document.querySelector('#art > *').getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; })()`);
    const pad = item.slot === 'gem' || item.slot === 'kit' ? 0 : 30;   // a gem replaces the design's own gem picture, which is cut to its edges
    const shot = await c.send('Page.captureScreenshot', { format: 'png', clip: { x: r.x - pad, y: r.y - pad, width: r.w + 2 * pad, height: r.h + 2 * pad, scale: 1 } });
    fs.writeFileSync(path.join(OUT, item.id.replaceAll('.', '-') + '.png'), Buffer.from(shot.data, 'base64'));
    fs.rmSync(tmp, { force: true });
  }
  console.log(`drew ${gems.length + minis.length + kit.length} pictures into ${OUT}`);
} finally {
  await stop(chrome, c);
}
