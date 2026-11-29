// Design → game converter.
//
// Renders every reference screen of the design handoff (docs/design/kiy-design-handoff/reference/html)
// in headless Chrome at 390×844, exactly as the designer's CSS draws it, and writes for each screen:
//   client/Assets/_Project/Resources/Design/<Screen>.json   the element tree: boxes, text runs, images, links
//   client/Assets/_Project/Resources/Design/<Screen>/*.png  baked pictures (gradients, shadows, glows, art)
// The handoff asks for exactly this split (HANDOFF.md §3.3): effects UI Toolkit cannot draw are baked,
// everything else (positions, solid fills, borders, radii, text) stays live in the game.
//
//   node tools/design/convert.mjs [Screen ...]      (then python3 tools/design/trim.py)
// Needs Google Chrome. The network is blocked: fonts come from client/Assets/_Project/Resources/Fonts.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const ROOT = path.resolve(import.meta.dirname, '../..');
const HTML = path.join(ROOT, 'docs/design/kiy-design-handoff/reference/html');
const FONTS = path.join(ROOT, 'client/Assets/_Project/Resources/Fonts');
const OUT = path.join(ROOT, 'client/Assets/_Project/Resources/Design');
const CHROME = '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const SCALE = 3;
export const SCREENS = ['Splash', 'Lobbi', 'Rejimler', 'VS', 'Oyun', 'OyunKlub', 'Netice', 'Liqalar', 'Turnirler', 'Magaza', 'KiyDetal', 'KlubPass', 'ProfilOtagi', 'GununZerbesi', 'Dostlar', 'Ayarlar'];

// ------------------------------------------------------------------ Chrome over the DevTools protocol

export async function launch() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'kiy-chrome-'));
  const port = 9300 + Math.floor(Math.random() * 500);
  const proc = spawn(CHROME, ['--headless=new', '--disable-gpu', '--hide-scrollbars', `--remote-debugging-port=${port}`,
    `--user-data-dir=${dir}`, '--allow-file-access-from-files', '--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE localhost',
    '--font-render-hinting=none', 'about:blank'], { stdio: 'ignore' });
  for (let i = 0; i < 300; i++) {
    try {
      const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
      const page = list.find(t => t.type === 'page');
      if (page) return { proc, dir, ws: page.webSocketDebuggerUrl };
    } catch { /* not up yet */ }
    await new Promise(r => setTimeout(r, 100));
  }
  throw new Error('Chrome did not start');
}

export function cdp(url) {
  const ws = new WebSocket(url);
  let seq = 0;
  const pending = new Map(), waiters = [];
  ws.onmessage = ev => {
    const m = JSON.parse(ev.data);
    if (m.id && pending.has(m.id)) {
      const { resolve, reject } = pending.get(m.id);
      pending.delete(m.id);
      m.error ? reject(new Error(m.error.message)) : resolve(m.result);
    } else if (m.method) {
      for (const w of waiters.splice(0)) (w.method === m.method ? w.resolve : (x => waiters.push(w)))(m.params);
    }
  };
  const ready = new Promise(r => { ws.onopen = r; });
  return {
    ready,
    send: (method, params = {}) => new Promise((resolve, reject) => { const id = ++seq; pending.set(id, { resolve, reject }); ws.send(JSON.stringify({ id, method, params })); }),
    once: method => new Promise(resolve => waiters.push({ method, resolve })),
    close: () => ws.close(),
  };
}

export async function evaluate(c, expression) {
  const r = await c.send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
  return r.result.value;
}

// ------------------------------------------------------------------ what runs inside the page

export const FONT_CSS = () => {
  const faces = [
    ['Inter', 400, 'normal', 'Inter-Regular.ttf'], ['Inter', 500, 'normal', 'Inter-Medium.ttf'], ['Inter', 600, 'normal', 'Inter-SemiBold.ttf'],
    ['Inter', 700, 'normal', 'Inter-Bold.ttf'], ['Inter', 800, 'normal', 'Inter-ExtraBold.ttf'],
    ['Playfair Display', 600, 'normal', 'PlayfairDisplay-SemiBold.ttf'], ['Playfair Display', 700, 'normal', 'PlayfairDisplay-Bold.ttf'],
    ['Playfair Display', 600, 'italic', 'PlayfairDisplay-SemiBoldItalic.ttf'], ['Playfair Display', 700, 'italic', 'PlayfairDisplay-BoldItalic.ttf'],
  ];
  return faces.map(([f, w, s, file]) => `@font-face{font-family:'${f}';font-weight:${w};font-style:${s};src:url("file://${path.join(FONTS, file)}") format("truetype")}`).join('\n');
};

// Classes drawn as one picture with everything inside (art, icons, gradient text).
const WHOLE = ['tbl', 'b', 'cue', 'lg', 'coin', 'chalk', 'pk', 'emblem', 'rays', 'ring', 'halo', 'aim', 'aim-d', 'ghost', 'dm', 'gt', 'rule', 'rule-n', 'dot-on', 'sheen'];

const EXTRACT = `(() => {
  const WHOLE = new Set(${JSON.stringify(WHOLE)});
  const root = document.querySelector('.ph');
  const R = root.getBoundingClientRect();
  const nodes = [];
  let nextId = 0;
  const px = v => parseFloat(v) || 0;
  const rect = r => ({ x: +(r.left - R.left).toFixed(2), y: +(r.top - R.top).toFixed(2), w: +r.width.toFixed(2), h: +r.height.toFixed(2) });

  function pseudoDraws(el, which) {
    const s = getComputedStyle(el, which);
    return s.content && s.content !== 'none' && s.content !== 'normal' && s.display !== 'none';
  }
  function needsBake(el, cs) {
    if (cs.backgroundImage !== 'none' || cs.boxShadow !== 'none' || cs.filter !== 'none' || cs.backdropFilter !== 'none') return true;
    if (cs.maskImage && cs.maskImage !== 'none') return true;
    if (cs.webkitMaskImage && cs.webkitMaskImage !== 'none') return true;
    return pseudoDraws(el, '::before') || pseudoDraws(el, '::after');
  }
  function isWhole(el, cs) {
    if (el instanceof SVGElement) return true;
    if (el.tagName === 'IMG') return true;
    for (const c of el.classList) if (WHOLE.has(c)) return true;
    if (cs.transform !== 'none' || cs.perspective !== 'none') return true;
    if ((cs.webkitBackgroundClip || cs.backgroundClip) === 'text') return true;
    return false;
  }
  function borders(cs) {
    const s = ['Top', 'Right', 'Bottom', 'Left'];
    return { bw: s.map(k => px(cs['border' + k + 'Width'])), bc: s.map(k => cs['border' + k + 'Color']),
             br: [cs.borderTopLeftRadius, cs.borderTopRightRadius, cs.borderBottomRightRadius, cs.borderBottomLeftRadius].map(px) };
  }
  // text-decoration is not inherited in the computed style; look up the ancestors that set it
  function deco(cs, kind) {
    return (cs.textDecorationLine || '').includes(kind);
  }
  function font(cs) {
    const fam = cs.fontFamily.split(',')[0].replace(/["']/g, '').trim();
    const ls = cs.letterSpacing === 'normal' ? 0 : px(cs.letterSpacing);
    return { family: fam, weight: +cs.fontWeight, italic: cs.fontStyle === 'italic', size: px(cs.fontSize), color: cs.color, ls,
             align: cs.textAlign, upper: cs.textTransform === 'uppercase', shadow: cs.textShadow !== 'none' ? cs.textShadow : null,
             strike: deco(cs, 'line-through'), underline: deco(cs, 'underline') };
  }
  // split a text node into its rendered lines
  function lines(tn) {
    const out = [], text = tn.textContent, range = document.createRange();
    let start = 0, lastTop = null, cur = '';
    for (let i = 0; i < text.length; i++) {
      range.setStart(tn, i); range.setEnd(tn, i + 1);
      const rs = range.getClientRects();
      if (!rs.length) { cur += text[i]; continue; }
      const top = Math.round(rs[0].top);
      if (lastTop !== null && Math.abs(top - lastTop) > 2 && cur.trim()) { out.push([start, i]); start = i; cur = ''; }
      lastTop = top; cur += text[i];
    }
    if (text.slice(start).trim()) out.push([start, text.length]);
    return out.map(([a, b]) => {
      range.setStart(tn, a); range.setEnd(tn, b);
      // trim spaces at the ends so the box hugs the glyphs
      let s = text.slice(a, b); const lead = s.length - s.trimStart().length, trail = s.length - s.trimEnd().length;
      range.setStart(tn, a + lead); range.setEnd(tn, b - trail);
      const r = range.getBoundingClientRect();
      return { text: s.trim(), r };
    }).filter(l => l.text && l.r.width > 0);
  }

  function walk(el, parent) {
    const cs = getComputedStyle(el);
    if (cs.display === 'none' || cs.visibility === 'hidden' || +cs.opacity === 0) return;
    const r = el.getBoundingClientRect();
    const tag = el.tagName.toLowerCase();
    if (['script', 'style', 'link', 'meta', 'title', 'br'].includes(tag)) return;
    const node = { id: nextId++, parent, tag, kind: 'box', cls: [...el.classList].join(' '), ...rect(r) };
    if (el.getAttribute && el.getAttribute('href')) node.href = el.getAttribute('href').replace(/\\.html$/, '');
    if (+cs.opacity < 1) node.opacity = +cs.opacity;
    if (cs.overflow === 'hidden' || cs.overflowX === 'hidden') node.clip = true;
    if (el.getAttribute && el.getAttribute('aria-hidden') === 'true') node.deco = true;
    nodes.push(node);
    if (r.width < 0.5 || r.height < 0.5) { if (tag !== 'input' && !el.childNodes.length) return; }

    if (tag === 'input') {
      node.kind = 'input'; node.placeholder = el.getAttribute('placeholder') || ''; node.font = font(cs);
      node.placeholderColor = getComputedStyle(el, '::placeholder').color;
      node.padLeft = px(cs.paddingLeft);
      Object.assign(node, borders(cs)); node.bg = cs.backgroundColor;
      if (needsBake(el, cs)) { node.bake = 'own'; el.dataset.kiyBake = node.id; }
      return;
    }
    if (isWhole(el, cs)) {
      node.kind = 'img'; node.bake = 'whole'; el.dataset.kiyBake = node.id;
      const t = el.textContent.trim(); if (t) node.alt = t;
      return;
    }
    node.kind = 'box';
    Object.assign(node, borders(cs));
    node.bg = cs.backgroundColor;
    if (needsBake(el, cs)) { node.bake = 'own'; el.dataset.kiyBake = node.id; }
    for (const child of el.childNodes) {
      if (child.nodeType === 3) {
        if (!child.textContent.trim()) continue;
        const f = font(cs);
        for (let a = el; a && a !== root.parentElement; a = a.parentElement) {
          const acs = getComputedStyle(a);
          if (deco(acs, 'line-through')) f.strike = true;
          if (deco(acs, 'underline')) f.underline = true;
        }
        for (const l of lines(child)) {
          let text = l.text.replace(/\\s+/g, ' ');
          if (f.upper) text = text.toLocaleUpperCase('az');
          nodes.push({ id: nextId++, parent: node.id, kind: 'text', text, font: f, ...rect(l.r) });
        }
      } else if (child.nodeType === 1) walk(child, node.id);
    }
  }
  walk(root, -1);
  const byId = new Map(nodes.map(n => [n.id, n]));
  for (const n of nodes) {
    if (!n.href) continue;
    const t = nodes.find(m => m.kind === 'text' && (() => { for (let p = m.parent; p !== -1 && p !== undefined; p = byId.get(p)?.parent) if (p === n.id) return true; return false; })());
    n.label = t ? t.text : '';
  }
  return { w: R.width, h: R.height, title: document.title, nodes };
})()`;

// Hides everything except one element (and, for 'own', hides its children and its own text) so it can be shot alone.
const ISOLATE = (id, mode) => `(() => {
  let s = document.getElementById('kiy-isolate');
  if (!s) { s = document.createElement('style'); s.id = 'kiy-isolate'; document.head.appendChild(s); }
  const sel = '[data-kiy-bake="${id}"]';
  s.textContent = 'html,body,.x-dc{background:transparent!important} *{visibility:hidden!important} '
    + sel + '{visibility:visible!important} '
    + (${JSON.stringify(mode)} === 'whole'
        ? sel + ' *{visibility:visible!important}'
        : sel + ' *{visibility:hidden!important} ' + sel + '{-webkit-text-fill-color:transparent!important;text-shadow:none!important}');
  const r = document.querySelector(sel).getBoundingClientRect();
  return { x: r.left, y: r.top, w: r.width, h: r.height };
})()`;

// ------------------------------------------------------------------ one screen

async function convert(c, screen) {
  const file = path.join(HTML, screen + '.html');
  let html = fs.readFileSync(file, 'utf8')
    .replace(/<link[^>]+fonts\.googleapis[^>]*>/g, '')
    .replace('</head>', `<style>${FONT_CSS()}</style></head>`);
  const tmp = path.join(HTML, `.${screen}.render.html`);
  fs.writeFileSync(tmp, html);
  try {
    await c.send('Page.navigate', { url: 'file://' + tmp });
    await c.once('Page.loadEventFired');
    await evaluate(c, 'document.fonts.ready.then(() => document.fonts.size)');
    await evaluate(c, `(async () => { for (const f of ['400 12px Inter','500 12px Inter','600 12px Inter','700 12px Inter','800 12px Inter','600 12px "Playfair Display"','700 12px "Playfair Display"','italic 600 12px "Playfair Display"','italic 700 12px "Playfair Display"']) await document.fonts.load(f, 'Qəbul İş'); return true; })()`);
    await new Promise(r => setTimeout(r, 150));

    const dir = path.join(OUT, screen);
    fs.rmSync(dir, { recursive: true, force: true });
    fs.mkdirSync(dir, { recursive: true });

    // the reference picture of the whole screen, for side-by-side checks
    const full = await c.send('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width: 390, height: 844, scale: 1 } });
    fs.writeFileSync(path.join(ROOT, 'logs/design', screen + '.ref.png'), Buffer.from(full.data, 'base64'));

    const tree = await evaluate(c, EXTRACT);
    await c.send('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } });
    let baked = 0;
    for (const n of tree.nodes) {
      if (!n.bake) continue;
      const r = await evaluate(c, ISOLATE(n.id, n.bake));
      // room for shadows and glows that spill outside the box; trim.py cuts the empty edges away
      const pad = 150;
      const x = Math.max(0, r.x - pad), y = Math.max(0, r.y - pad);
      const w = Math.min(390, r.x + r.w + pad) - x, h = Math.min(844, r.y + r.h + pad) - y;
      if (w <= 0 || h <= 0) { n.bake = null; continue; }
      const shot = await c.send('Page.captureScreenshot', { format: 'png', clip: { x, y, width: w, height: h, scale: 1 }, captureBeyondViewport: false });
      n.img = `${n.id}.png`;
      n.imgRect = { x: +(x).toFixed(2), y: +(y).toFixed(2), w: +w.toFixed(2), h: +h.toFixed(2) };
      fs.writeFileSync(path.join(dir, n.img), Buffer.from(shot.data, 'base64'));
      baked++;
    }
    await evaluate(c, `document.getElementById('kiy-isolate')?.remove(), true`);
    await c.send('Emulation.setDefaultBackgroundColorOverride', {});
    tree.screen = screen;
    tree.scale = SCALE;
    fs.writeFileSync(path.join(OUT, screen + '.json'), JSON.stringify(tree));
    console.log(`${screen}: ${tree.nodes.length} nodes, ${baked} baked`);
  } finally {
    fs.rmSync(tmp, { force: true });
  }
}

// ------------------------------------------------------------------ main

export async function stop(chrome, c) {
  c.close();
  const exited = new Promise(r => chrome.proc.once('exit', r));
  chrome.proc.kill();
  await exited;
  try { fs.rmSync(chrome.dir, { recursive: true, force: true }); } catch { /* still flushing */ }
}

if (import.meta.url === 'file://' + process.argv[1]) {
const only = process.argv.slice(2);
const screens = only.length ? only : SCREENS;
fs.mkdirSync(OUT, { recursive: true });
fs.mkdirSync(path.join(ROOT, 'logs/design'), { recursive: true });
const chrome = await launch();
const c = cdp(chrome.ws);
await c.ready;
try {
  await c.send('Page.enable');
  await c.send('Runtime.enable');
  await c.send('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: SCALE, mobile: true });
  for (const s of screens) await convert(c, s);
} finally {
  c.close();
  const exited = new Promise(r => chrome.proc.once('exit', r));
  chrome.proc.kill();
  await exited;
  try { fs.rmSync(chrome.dir, { recursive: true, force: true }); } catch { /* Chrome may still be flushing its profile */ }
}
}
