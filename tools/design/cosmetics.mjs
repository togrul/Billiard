// Pictures of the cosmetics collection, cut out of the designer's own sheets (docs/design/kiy-cosmetics-handoff/
// reference/html, K1–K6), so the store, the item page, the versus screen and the profile show every item exactly
// as it was drawn.
//   node tools/design/cosmetics.mjs
//     → client/Assets/_Project/Resources/DesignArt/<id>.png        the item alone on transparent (cue, table, balls,
//                                                                   ring of a frame, icon of an emote) or its tile
//                                                                   (effects, room decor, nameplates)
//     → client/Assets/_Project/Resources/DesignArt/card-<id>.png   the item on its stage, as on the designer's card
//     → client/Assets/_Project/Resources/cosmetics-style.json      what the game needs that only the CSS knows: the
//                                                                   nameplate's colour, glow and title, the emote's colours
// Cards are matched to catalog items in order within each sheet and checked by name.
import fs from 'node:fs';
import path from 'node:path';
import { launch, cdp, evaluate, FONT_CSS, stop } from './convert.mjs';

const ROOT = path.resolve(import.meta.dirname, '../..');
const SRC = path.join(ROOT, 'docs/design/kiy-cosmetics-handoff');
const OUT = path.join(ROOT, 'client/Assets/_Project/Resources/DesignArt');
const STYLE = path.join(ROOT, 'client/Assets/_Project/Resources/cosmetics-style.json');
const handoff = JSON.parse(fs.readFileSync(path.join(SRC, 'catalog.json'), 'utf8'));
const items = handoff.items;
const of = type => items.filter(i => i.type === type);

// sheet → the cards it has, in document order: [selector of the card, its art, its name, catalog items]
const SHEETS = [
  ['Kiyler', [['.card.ck', '.stage', '.nm .disp', of('cue')]]],
  ['Stollar', [['.card.tc', '.tw', '.hd .disp', of('table')]]],
  ['Daslar', [['.card.dc', '.stg', '.hd .disp', of('ball_set')]]],
  ['Effektler', [['.card.tl', '.fx', '.cp b', [...of('pocket_effect'), ...of('break_trail'), ...of('aim_line_style'), ...of('victory_effect')]]]],
  ['ProfilKosmetika', [['.card.tl', '.fx', '.cp b', [...of('avatar_frame'), ...of('nameplate'), ...of('room_decor')]], ['.emo', null, null, of('emote')]]],
  ['Kolleksiyalar', [['.card.bc', '.hero', '.ttl .disp', handoff.bundles]]],
];

const norm = s => (s || '').toLocaleLowerCase('az').replace(/[^\p{L}\p{N}]+/gu, ' ').trim();
const sameName = (card, item) => {
  const a = norm(card), b = norm(item.name.az);
  return a === b || b.startsWith(a) || b.includes(a) || a.includes(b);
};

fs.mkdirSync(OUT, { recursive: true });
const styles = {};
const chrome = await launch();
const c = cdp(chrome.ws);
await c.ready;
let drawn = 0, problems = 0;
try {
  await c.send('Page.enable');
  await c.send('Emulation.setDeviceMetricsOverride', { width: 1760, height: 1400, deviceScaleFactor: 2, mobile: false });
  await c.send('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } });
  for (const [sheet, groups] of SHEETS) {
    // the sheet with the fonts the game ships (no network), the page background transparent for the bare pictures
    const html = fs.readFileSync(path.join(SRC, 'reference/html', sheet + '.html'), 'utf8')
      .replace(/<link href="https:\/\/fonts[^>]*>/g, '')
      .replace('</head>', `<style>${FONT_CSS()}</style></head>`);
    const tmp = path.join(SRC, 'reference/html', `.render-${sheet}.html`);
    fs.writeFileSync(tmp, html);
    await c.send('Page.navigate', { url: 'file://' + tmp });
    await c.once('Page.loadEventFired');
    await evaluate(c, 'document.fonts.ready.then(() => true)');
    const size = await evaluate(c, '(() => { const g = document.querySelector(".grain"); return { w: g.scrollWidth, h: g.scrollHeight }; })()');
    await c.send('Emulation.setDeviceMetricsOverride', { width: Math.ceil(size.w), height: Math.ceil(size.h), deviceScaleFactor: 2, mobile: false });

    for (const [cardSel, artSel, nameSel, list] of groups) {
      const count = await evaluate(c, `document.querySelectorAll(${JSON.stringify(cardSel)}).length`);
      if (count !== list.length) { console.error(`${sheet}: ${count} cards for ${list.length} items (${cardSel})`); problems++; }
      for (let i = 0; i < Math.min(count, list.length); i++) {
        const item = list[i];
        const q = `document.querySelectorAll(${JSON.stringify(cardSel)})[${i}]`;
        // the card's name, checked against the catalog
        const name = nameSel ? await evaluate(c, `${q}.querySelector(${JSON.stringify(nameSel)}).textContent`)
          : await evaluate(c, `${q}.textContent`);
        if (!sameName(name, item)) { console.error(`${sheet} #${i + 1}: card "${name}" is not ${item.id} (${item.name.az})`); problems++; }

        const shoot = async (expr, file, prepare, restore) => {
          if (prepare) await evaluate(c, prepare);
          const r = await evaluate(c, `(() => { const r = (${expr}).getBoundingClientRect(); return { x: r.left + scrollX, y: r.top + scrollY, w: r.width, h: r.height }; })()`);
          // room for the glow and the shadow around a lone item; tiles are cut at their edges
          const pad = file.startsWith('card-') || !['cue', 'table', 'ball_set', 'avatar_frame'].includes(item.type) ? 0 : 24;
          const shot = await c.send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip: { x: r.x - pad, y: r.y - pad, width: r.w + 2 * pad, height: r.h + 2 * pad, scale: 1 } });
          fs.writeFileSync(path.join(OUT, file + '.png'), Buffer.from(shot.data, 'base64'));
          if (restore) await evaluate(c, restore);
          drawn++;
        };
        // hide the rarity tag and the edition note on the stage (the game draws its own, translated)
        const hideTags = `${q}.querySelectorAll('.tag,.lim').forEach(t => t.style.visibility = 'hidden')`;
        const showTags = `${q}.querySelectorAll('.tag,.lim').forEach(t => t.style.visibility = '')`;
        // everything transparent but the item itself
        const bare = (art) => `(() => { document.body.dataset.bare = 1; ${hideTags};
          const st = document.getElementById('bare') || document.head.appendChild(Object.assign(document.createElement('style'), { id: 'bare' }));
          st.textContent = 'html,body,.x-dc,.grain{background:transparent!important}.grain::before,.grain::after,.stg::before{display:none!important}';
          const card = ${q}; card.dataset.bg = card.getAttribute('style') || '';
          card.style.background = 'none'; card.style.boxShadow = 'none'; card.style.border = '0';
          for (const ch of card.children) if (ch !== ${art}) ch.style.visibility = 'hidden';
          const a = ${art}; a.dataset.bg = a.getAttribute('style') || ''; a.style.background = 'none'; a.style.boxShadow = 'none';
          document.querySelectorAll('header,.rule,.sec > .sh').forEach(h => h.style.visibility = 'hidden');
          document.querySelectorAll(${JSON.stringify(cardSel)}).forEach(o => { if (o !== card) o.style.visibility = 'hidden'; });
          return true; })()`;
        const unbare = (art) => `(() => { document.getElementById('bare').textContent = ''; ${showTags};
          const card = ${q}; card.setAttribute('style', card.dataset.bg);
          for (const ch of card.children) ch.style.visibility = '';
          const a = ${art}; a.setAttribute('style', a.dataset.bg);
          document.querySelectorAll('header,.rule,.sec > .sh').forEach(h => h.style.visibility = '');
          document.querySelectorAll(${JSON.stringify(cardSel)}).forEach(o => o.style.visibility = '');
          return true; })()`;

        if (item.type === 'emote') {
          // the bubble's colours and its icon; the game writes the words itself (translated)
          styles[item.id] = await evaluate(c, `(() => { const e = ${q}, i = e.querySelector('i'), s = getComputedStyle(e), si = getComputedStyle(i);
            return { bubble: s.backgroundColor, text: s.color, iconBg: si.backgroundColor, icon: si.color }; })()`);
          await shoot(`${q}.querySelector('i')`, item.id, `(() => { document.querySelectorAll('.card,.grain').forEach(x => x.style.background='transparent'); return true; })()`);
          continue;
        }
        const art = `${q}.querySelector(${JSON.stringify(artSel)})`;
        // the designer's line about the item (cues, tables, balls, bundles), for the item page
        const desc = await evaluate(c, `(() => { const m = ${q}.querySelector('.meta, .ttl .sub'); if (!m) return '';
          const x = m.cloneNode(true); x.querySelectorAll('.pr').forEach(p => p.remove());
          // "Naxış · <b>Qoz</b>" pairs become specs (label, value); a plain sentence stays a description
          const specs = [...x.querySelectorAll('b')].map(b => { let t = b.previousSibling, l = '';
            while (t && t.nodeType === 3 && !l.trim()) { l = t.textContent; t = t.previousSibling; }
            return [l.replace(/·/g, '').trim(), b.textContent.trim()]; });
          return specs.length ? { specs: specs.map(p => p.join('|')) } : { desc: x.textContent.replace(/\\s+/g, ' ').trim() }; })()`);
        if (desc) styles[item.id] = { ...(styles[item.id] || {}), ...desc };
        // the card picture: the stage as drawn, without its tag
        await shoot(art, 'card-' + item.id, hideTags, showTags);
        if (handoff.bundles.includes(item)) continue;
        if (['cue', 'table', 'ball_set'].includes(item.type)) {
          await shoot(art, item.id, bare(art), unbare(art));
        } else if (item.type === 'avatar_frame') {
          // the ring alone (the game puts the player's own avatar inside)
          // the avatar's place is cut out of the ring with a mask the size of the avatar
          const hole = `(() => { ${bare(art)}; const f = ${art}.querySelector('.fr'), sp = f.querySelector('span');
            const fr = f.getBoundingClientRect(), r = sp.getBoundingClientRect();
            const cx = r.left + r.width / 2 - fr.left, cy = r.top + r.height / 2 - fr.top, rad = r.width / 2 - 0.5;
            sp.style.visibility = 'hidden';
            // a mask much larger than the ring, so crowns and flames around it stay (the hole is at its centre)
            const m = 'radial-gradient(circle at center, transparent ' + rad + 'px, #000 ' + (rad + 0.6) + 'px) center / 1200px 1200px no-repeat no-clip';
            f.style.webkitMask = f.style.mask = m;
            return true; })()`;
          await shoot(`${art}.querySelector('.fr')`, item.id, hole,
            `(() => { const f = ${art}.querySelector('.fr'); f.querySelector('span').style.visibility=''; f.style.webkitMask = f.style.mask = ''; ${unbare(art)}; return true; })()`);
          styles[item.id] = { ...(styles[item.id] || {}), ...await evaluate(c, `(() => { const f = ${art}.querySelector('.fr'), sp = f.querySelector('span'), fr = f.getBoundingClientRect(), r = sp.getBoundingClientRect();
            return { ring: getComputedStyle(f).getPropertyValue('--ring').trim(), hole: r.width / (fr.width + 48) }; })()`) };   // the avatar's share of the picture (24 of room each side)
          continue;
        } else if (item.type === 'nameplate') {
          await shoot(art, item.id, hideTags, showTags);
          styles[item.id] = { ...(styles[item.id] || {}), ...await evaluate(c, `(() => { const np = ${art}.querySelector('.np'), n = np.children[0], t = np.children[1], s = getComputedStyle(n), st = getComputedStyle(t);
            return { color: s.color, font: s.fontFamily, weight: s.fontWeight, italic: s.fontStyle === 'italic', shadow: s.textShadow,
                     gradient: n.classList.contains('gt'), title: t.textContent.trim(), titleColor: st.color }; })()`) };
        } else {
          // effects and room decor: the tile is the picture
          await shoot(art, item.id, hideTags, showTags);
        }
      }
    }
    if (sheet === 'Stollar') {
      const extra = handoff.bundles.flatMap(b => b.newItems || []).filter(n => n.type === 'table');
      for (const item of extra) {
        const like = of('table').findIndex(t => t.colors.rail === item.colors.rail);
        const q = `document.querySelectorAll('.card.tc')[${like}]`, art = `${q}.querySelector('.tw')`;
        await evaluate(c, `(() => { const cl = ${art}.querySelector('.cloth'); cl.dataset.f = cl.style.getPropertyValue('--felt'); cl.style.setProperty('--felt', '${item.colors.felt}');
          ${q}.querySelectorAll('.tag').forEach(t => t.style.visibility = 'hidden'); return true; })()`);
        for (const [file, sel, hide] of [['card-' + item.id, art, ''], [item.id, art, '']]) {
          const bareIt = file !== 'card-' + item.id;
          if (bareIt) await evaluate(c, `(() => { const st = document.getElementById('bare') || document.head.appendChild(Object.assign(document.createElement('style'), { id: 'bare' }));
            st.textContent = 'html,body,.x-dc,.grain{background:transparent!important}.grain::before,.grain::after{display:none!important}';
            document.querySelectorAll('.card.tc').forEach(o => o.style.visibility = 'hidden'); document.querySelectorAll('header,.rule').forEach(h => h.style.visibility = 'hidden');
            const a = ${art}; a.style.visibility = 'visible'; a.dataset.bg = a.getAttribute('style') || ''; a.style.background = 'none'; a.style.boxShadow = 'none';
            ${hide ? `a.querySelectorAll('${hide}').forEach(x => x.style.visibility = 'hidden');` : ''} return true; })()`);
          const r = await evaluate(c, `(() => { const r = (${sel}).getBoundingClientRect(); return { x: r.left + scrollX, y: r.top + scrollY, w: r.width, h: r.height }; })()`);
          const pad = file === item.id ? 24 : 0;
          const shot = await c.send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip: { x: r.x - pad, y: r.y - pad, width: r.w + 2 * pad, height: r.h + 2 * pad, scale: 1 } });
          fs.writeFileSync(path.join(OUT, file + '.png'), Buffer.from(shot.data, 'base64'));
          drawn++;
          if (bareIt) await evaluate(c, `(() => { document.getElementById('bare').textContent = ''; document.querySelectorAll('.card.tc, header, .rule').forEach(o => o.style.visibility = '');
            const a = ${art}; a.setAttribute('style', a.dataset.bg); a.querySelectorAll('.b,.pk,.dm').forEach(x => x.style.visibility = ''); return true; })()`);
        }
        await evaluate(c, `(() => { const cl = ${art}.querySelector('.cloth'); cl.style.setProperty('--felt', cl.dataset.f); ${q}.querySelectorAll('.tag').forEach(t => t.style.visibility = ''); return true; })()`);
      }
    }
    fs.rmSync(tmp, { force: true });
  }
  fs.writeFileSync(STYLE, JSON.stringify({ entries: Object.entries(styles).map(([id, v]) => ({ id, ...v })) }, null, 1));
  console.log(`drew ${drawn} pictures into ${OUT}${problems ? `, ${problems} problems` : ''}`);
} finally {
  await stop(chrome, c);
}
if (problems) process.exit(1);
