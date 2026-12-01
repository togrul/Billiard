/*
 * Kiy item art: draws a cosmetic from its catalog fields, in the style of the designers' pictures, so the admin panel can
 * show a live preview and send the game every picture a new item needs (no artist, no app update):
 *
 *   DesignArt/<id>          the item's picture (list, profile, VS)          DesignArt/card-<id>   its store card
 *   CueSkins/<id>           the 3D cue's skin (u round, v along; tip at the bottom row), as tools/design/cosmetics_textures.py
 *   BallSets/<id>/ball_NN   16 equirectangular ball textures (same model as cosmetics_textures.py render_ball)
 *   Felts/<id>              a patterned / emblemed felt, turned along the table
 *
 * KiyArt.files(type, id, look, style, name) → { "<path>.png|jpg": dataURL }; KiyArt.preview(el, …) fills a preview box.
 * Only looks: nothing here changes how a ball or a cue behaves.
 */
(function () {
    'use strict';

    // ------------------------------------------------------------------ colours

    function hex(h, fallback) {
        if (typeof h !== 'string') return fallback || [240, 236, 226];
        h = h.trim();
        let m = /^#([0-9a-f]{6})([0-9a-f]{2})?$/i.exec(h);
        if (m) return [parseInt(m[1].slice(0, 2), 16), parseInt(m[1].slice(2, 4), 16), parseInt(m[1].slice(4, 6), 16)];
        m = /^rgba?\(\s*(\d+)[ ,]+(\d+)[ ,]+(\d+)/i.exec(h);
        if (m) return [+m[1], +m[2], +m[3]];
        return fallback || [240, 236, 226];
    }
    const css = (c, a) => a === undefined ? `rgb(${c[0]},${c[1]},${c[2]})` : `rgba(${c[0]},${c[1]},${c[2]},${a})`;
    const mix = (a, b, t) => [0, 1, 2].map(i => Math.round(a[i] + (b[i] - a[i]) * t));
    const lighter = (c, t) => mix(c, [255, 255, 255], t);
    const darker = (c, t) => mix(c, [0, 0, 0], t);
    const toHex = c => '#' + c.map(v => Math.max(0, Math.min(255, v)).toString(16).padStart(2, '0')).join('').toUpperCase();

    function canvas(w, h) {
        const c = document.createElement('canvas');
        c.width = w; c.height = h;
        return c;
    }

    // a seeded random, so a pattern looks the same every time it is drawn
    function rng(seed) {
        let s = 0;
        for (const ch of String(seed)) s = (s * 31 + ch.charCodeAt(0)) >>> 0;
        return () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; };
    }

    function roundRect(g, x, y, w, h, r) {
        g.beginPath();
        g.moveTo(x + r, y);
        g.arcTo(x + w, y, x + w, y + h, r); g.arcTo(x + w, y + h, x, y + h, r);
        g.arcTo(x, y + h, x, y, r); g.arcTo(x, y, x + w, y, r);
        g.closePath();
    }

    // the store's felt card background (pocket, trail, aim, ball set cards)
    function feltCard(g, w, h, felt) {
        const c = hex(felt, [11, 92, 65]);
        const grad = g.createRadialGradient(w / 2, h / 2, 10, w / 2, h / 2, Math.max(w, h) * 0.7);
        grad.addColorStop(0, css(lighter(c, 0.12)));
        grad.addColorStop(1, css(darker(c, 0.35)));
        g.fillStyle = '#0b0b0c'; g.fillRect(0, 0, w, h);
        roundRect(g, 3, 3, w - 6, h - 6, 18);
        g.fillStyle = grad; g.fill();
        g.strokeStyle = css(lighter(c, 0.25), 0.5); g.lineWidth = 2; g.stroke();
        // a fine woven grain
        const r = rng('felt' + w + h);
        g.save(); g.clip();
        for (let i = 0; i < w * h / 60; i++) {
            g.fillStyle = r() > 0.5 ? 'rgba(255,255,255,0.025)' : 'rgba(0,0,0,0.04)';
            g.fillRect(r() * w, r() * h, 1.5, 1.5);
        }
        g.restore();
    }

    function darkCard(g, w, h, tint) {
        const c = hex(tint, [40, 30, 20]);
        const grad = g.createRadialGradient(w / 2, h * 0.45, 4, w / 2, h / 2, Math.max(w, h) * 0.75);
        grad.addColorStop(0, css(mix(c, [12, 12, 14], 0.6)));
        grad.addColorStop(1, '#09090b');
        g.fillStyle = grad; g.fillRect(0, 0, w, h);
    }

    // ------------------------------------------------------------------ cue

    const METAL = { gold: [217, 176, 96], silver: [200, 205, 212], emerald_ring: [200, 205, 212] };
    // along the cue, tip (0) to butt (1)
    const Z = { tip: 0.006, ferrule: 0.018, shaft: 0.49, joint: 0.505, forearm: 0.62, wrap: 0.765, ring: 0.772, butt: 0.993 };   // as the designers' cues

    function cueRadius(t, H) { return H / 2 * (0.36 + 0.64 * Math.pow(t, 0.55)); }

    /** The cue lying left (tip) to right (butt) in a W × H box, as DesignArt/cue_*.png. */
    function drawCue(g, x0, y0, W, H, look, seed) {
        const cy = y0 + H / 2;
        const X = t => x0 + t * W;
        function band(t0, t1, fill) {
            g.beginPath();
            g.moveTo(X(t0), cy - cueRadius(t0, H)); g.lineTo(X(t1), cy - cueRadius(t1, H));
            g.lineTo(X(t1), cy + cueRadius(t1, H)); g.lineTo(X(t0), cy + cueRadius(t0, H));
            g.closePath();
            g.fillStyle = fill; g.fill();
        }
        function clipBand(t0, t1) {
            g.beginPath();
            g.moveTo(X(t0), cy - cueRadius(t0, H)); g.lineTo(X(t1), cy - cueRadius(t1, H));
            g.lineTo(X(t1), cy + cueRadius(t1, H)); g.lineTo(X(t0), cy + cueRadius(t0, H));
            g.closePath(); g.clip();
        }
        const forearm = hex(look.forearm, [74, 43, 23]), wrap = hex(look.wrap, [27, 27, 29]);
        const butt = hex(look.butt, [58, 36, 22]), accent = hex(look.accent, [242, 230, 207]);
        const carbon = look.shaft === 'carbon';
        const shaft = carbon ? [30, 30, 34] : [232, 207, 160];
        const metal = METAL[look.joint] || METAL.gold;

        band(0, Z.tip, '#3b6fd0');
        band(Z.tip, Z.ferrule, '#f3eee2');
        band(Z.ferrule, Z.shaft, css(shaft));
        band(Z.shaft, Z.joint, css(metal));
        band(Z.joint, Z.forearm, css(forearm));
        band(Z.forearm, Z.wrap, css(wrap));
        band(Z.wrap, Z.ring, css(accent));
        band(Z.ring, Z.butt, css(butt));
        band(Z.butt, 1, '#0d0d0e');

        // shaft grain (maple) or weave (carbon)
        g.save(); clipBand(Z.ferrule, Z.shaft);
        const r = rng(seed + 'grain');
        for (let i = 0; i < 90; i++) {
            const t = Z.ferrule + r() * (Z.shaft - Z.ferrule);
            g.fillStyle = carbon ? 'rgba(255,255,255,0.05)' : 'rgba(150,100,40,0.10)';
            g.fillRect(X(t), cy - H / 2, W * (0.01 + r() * 0.04), 1);
        }
        g.restore();

        // joint ring
        if (look.joint === 'emerald_ring') { g.save(); clipBand(Z.shaft, Z.joint); g.fillStyle = '#1f9b6a'; g.fillRect(X(Z.shaft + 0.005), cy - H, W * 0.006, H * 2); g.restore(); }

        // forearm pattern, in the accent colour
        g.save(); clipBand(Z.joint, Z.forearm);
        pattern(g, look.pattern || '', X(Z.joint), X(Z.forearm), cy, H, accent, forearm, seed);
        g.restore();

        // wrap: fine rings
        g.save(); clipBand(Z.forearm, Z.wrap);
        for (let x = X(Z.forearm); x < X(Z.wrap); x += 3) { g.fillStyle = 'rgba(255,255,255,0.07)'; g.fillRect(x, cy - H, 1, H * 2); }
        g.restore();

        // a lacquered, round look: light along the top, shade underneath
        g.save(); clipBand(0, 1);
        const sh = g.createLinearGradient(0, cy - H / 2, 0, cy + H / 2);
        sh.addColorStop(0, 'rgba(0,0,0,0.35)');
        sh.addColorStop(0.3, 'rgba(255,255,255,0.28)');
        sh.addColorStop(0.45, 'rgba(255,255,255,0.06)');
        sh.addColorStop(1, 'rgba(0,0,0,0.5)');
        g.fillStyle = sh; g.fillRect(x0, y0 - 2, W, H + 4);
        g.restore();
    }

    function pattern(g, p, xa, xb, cy, H, acc, base, seed) {
        const w = xb - xa, r = rng(seed + p);
        g.fillStyle = css(acc); g.strokeStyle = css(acc);
        if (p === 'points' || p === 'ivory_points') {
            // the classic points: long triangles from the wrap towards the joint
            for (const dy of [-0.5, 0, 0.5]) {
                g.beginPath();
                g.moveTo(xb, cy + dy * H - H * 0.3); g.lineTo(xa + w * 0.12, cy + dy * H); g.lineTo(xb, cy + dy * H + H * 0.3);
                g.closePath(); g.globalAlpha = dy === 0 ? 1 : 0.7; g.fill();
            }
            g.globalAlpha = 1;
        } else if (p === 'pinstripe') {
            for (let i = -2; i <= 2; i++) g.fillRect(xa, cy + i * H * 0.16, w, 1);
        } else if (p === 'amber_resin_flakes' || p === 'seed_dots') {
            for (let i = 0; i < (p === 'seed_dots' ? 40 : 70); i++) {
                g.globalAlpha = 0.5 + r() * 0.5;
                g.beginPath(); g.arc(xa + r() * w, cy + (r() - 0.5) * H, p === 'seed_dots' ? 1.3 : 0.8 + r() * 1.6, 0, Math.PI * 2); g.fill();
            }
            g.globalAlpha = 1;
        } else if (p === 'diagonal_waves') {
            g.lineWidth = 2;
            for (let x = xa - H; x < xb + H; x += H * 0.7) { g.beginPath(); g.moveTo(x, cy - H); g.bezierCurveTo(x + H * 0.4, cy - H * 0.2, x + H * 0.2, cy + H * 0.2, x + H * 0.8, cy + H); g.stroke(); }
        } else if (p === 'carpet_border_stripes') {
            g.lineWidth = 2;
            g.beginPath();
            for (let x = xa, k = 0; x < xb; x += H * 0.25, k++) g.lineTo(x, cy + (k % 2 ? -1 : 1) * H * 0.2);
            g.stroke();
            g.fillRect(xa, cy - H * 0.38, w, 1.5); g.fillRect(xa, cy + H * 0.38, w, 1.5);
        } else if (p === 'carbon_weave') {
            for (let x = xa; x < xb; x += 4) for (let y = cy - H; y < cy + H; y += 4) if (((x - xa) / 4 + (y - cy) / 4) % 2 < 1) { g.globalAlpha = 0.18; g.fillRect(x, y, 4, 4); }
            g.globalAlpha = 1;
        } else if (p === 'white_marble_gold_veins') {
            g.lineWidth = 1.2;
            for (let i = 0; i < 6; i++) { g.beginPath(); let y = cy + (r() - 0.5) * H; g.moveTo(xa, y); for (let x = xa; x < xb; x += 12) { y += (r() - 0.5) * 5; g.lineTo(x, y); } g.stroke(); }
        } else if (p === 'neon_lines_cyan_magenta') {
            g.shadowBlur = 6;
            g.shadowColor = '#5ff0ff'; g.fillStyle = '#5ff0ff'; g.fillRect(xa, cy - H * 0.14, w, 2);
            g.shadowColor = '#ff5fe0'; g.fillStyle = '#ff5fe0'; g.fillRect(xa, cy + H * 0.12, w, 2);
            g.shadowBlur = 0;
        } else if (p === 'engraved_gold') {
            g.lineWidth = 1;
            for (let x = xa + 6; x < xb; x += 14) { g.beginPath(); g.arc(x, cy, H * 0.22, 0, Math.PI * 1.5); g.stroke(); }
        }
    }

    function cueArt(id, look) {
        const W = 1450, H = 31;
        const art = canvas(W, H);
        drawCue(art.getContext('2d'), 0, 0, W, H, look, id);
        const card = canvas(1518, 116), g = card.getContext('2d');
        darkCard(g, 1518, 116, look.glow || look.forearm);
        if (look.glow) { g.shadowColor = css(hex(look.glow), 0.9); g.shadowBlur = 24; }
        g.drawImage(art, 34, 42);
        g.shadowBlur = 0;
        // the preview: the cue across a dark stage, as the store's item page shows it
        const show = canvas(720, 380), sg = show.getContext('2d');
        darkCard(sg, 720, 380, look.glow || look.forearm);
        sg.save(); sg.translate(360, 190); sg.rotate(-0.42);
        if (look.glow) { sg.shadowColor = css(hex(look.glow), 0.9); sg.shadowBlur = 30; }
        sg.drawImage(art, -380, -12, 760, 24);
        sg.restore();
        return { art, card, skin: cueSkin(art), show };
    }

    /** The 3D cue's skin from the drawn cue (cosmetics_textures.py cue_skin): 32 round × 1024 along, the tip at the bottom. */
    function cueSkin(art) {
        const g = art.getContext('2d'), w = art.width, h = art.height, px = g.getImageData(0, 0, w, h).data;
        const cols = [];
        for (let x = 0; x < w; x++) {
            let top = -1, bot = -1;
            for (let y = 0; y < h; y++) if (px[(y * w + x) * 4 + 3] > 200) { if (top < 0) top = y; bot = y; }
            if (top >= 0 && bot > top) cols.push([x, top, bot]);
        }
        const N = 32, L = 1024, out = canvas(N, L), og = out.getContext('2d'), img = og.createImageData(N, L);
        for (let u = 0; u < L; u++) {
            const [x, top, bot] = cols[Math.min(cols.length - 1, Math.floor(u / L * cols.length))];
            for (let v = 0; v < N; v++) {
                const t = 1 - Math.abs(v / (N - 1) * 2 - 1);
                const y = Math.min(h - 1, Math.round(top + t * (bot - top)));
                const s = (y * w + x) * 4, d = ((L - 1 - u) * N + v) * 4;
                img.data[d] = px[s]; img.data[d + 1] = px[s + 1]; img.data[d + 2] = px[s + 2]; img.data[d + 3] = 255;
            }
        }
        og.putImageData(img, 0, 0);
        return out;
    }

    // ------------------------------------------------------------------ balls

    const IVORY = [246, 241, 226], INK = [16, 16, 18], GOLD = [227, 188, 106];
    const DISC = 0.56, BAND = 0.62, DOT = 0.13;

    function ballStyle(look) {
        const f = look.finish || 'gloss';
        const pal = (look.palette || []).map(c => c ? hex(c, null) : null);
        while (pal.length < 8) pal.push(null);
        const body = look.body ? hex(look.body, null) : null;
        const st = { base: IVORY, disc: IVORY, ink: INK, ring: null, eight: hex(look.eight, [18, 18, 18]), eightInk: look.eightNumber ? hex(look.eightNumber, null) : null,
            colors: pal.slice(0, 7), cue: pal[7] || IVORY, finish: f };
        if (f === 'emissive_ring') Object.assign(st, { base: body || [11, 11, 18], disc: body || [11, 11, 18], ink: [240, 244, 255] });
        else if (f === 'black_lacquer_gold') Object.assign(st, { base: [14, 14, 16], disc: [14, 14, 16], ink: GOLD, ring: GOLD, colors: Array(7).fill([14, 14, 16]), cue: [236, 206, 140] });
        else if (f === 'galaxy') Object.assign(st, { base: [26, 20, 60], disc: [236, 232, 248] });
        else if (f === 'glass_core') Object.assign(st, { base: [226, 236, 246], disc: [250, 252, 255] });
        return st;
    }

    const decals = {};
    function decal(n, disc, ink, ring) {
        const key = [n, disc, ink, ring].join('|');
        if (decals[key]) return decals[key];
        const S = 128, c = canvas(S, S), g = c.getContext('2d');
        g.fillStyle = css(disc); g.fillRect(0, 0, S, S);
        if (ring) { g.strokeStyle = css(ring); g.lineWidth = 6; g.beginPath(); g.arc(S / 2, S / 2, S / 2 - 4, 0, Math.PI * 2); g.stroke(); }
        g.fillStyle = css(ink);
        g.font = `bold ${String(n).length === 1 ? 84 : 66}px "Rubik", "Arial Black", "Helvetica Neue", Arial, sans-serif`;
        g.textAlign = 'center'; g.textBaseline = 'middle';
        g.fillText(String(n), S / 2, S / 2 + 4);
        return (decals[key] = { px: g.getImageData(0, 0, S, S).data, S });
    }

    function hash3(x, y, z) { const v = Math.sin(x * 127.1 + y * 311.7 + z * 74.7) * 43758.5453; return v - Math.floor(v); }

    /** The colour of ball n at the point (dx, dy, dz) of its surface (dx towards the number). */
    function ballColour(n, st, dx, dy, dz) {
        const f = st.finish;
        const lat = Math.asin(Math.max(-1, Math.min(1, dy)));
        let colour = n === 8 ? st.eight : n === 0 ? st.cue : (st.colors[(n < 8 ? n : n - 8) - 1] || IVORY);
        const striped = n > 8;
        let c;
        if (n === 0) {
            c = st.cue;
            for (const s of [[1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]])
                if (dx * s[0] + dy * s[1] + dz * s[2] > Math.cos(DOT)) c = (f !== 'black_lacquer_gold' && f !== 'galaxy') ? [200, 30, 34] : GOLD;
            return c;
        }
        const band = Math.abs(lat) < BAND;
        if (f === 'emissive_ring') {
            c = (striped && band && Math.abs(lat) > BAND * 0.55) || (!striped && n !== 8 && Math.abs(lat) < 0.07) ? colour : st.base;
            if (n === 8) c = Math.abs(lat) > 0.05 ? st.base : [220, 230, 255];
        } else if (f === 'black_lacquer_gold') {
            c = striped && band && Math.abs(lat) > BAND * 0.6 ? GOLD : st.base;
        } else c = (!striped || band) ? colour : st.base;
        if (f === 'marble_veins') {
            const v = Math.sin(7 * dx + 3 * Math.sin(5 * dy + 2 * dz) + 5 * dz);
            if (Math.abs(v) < 0.07) c = mix(c, c[0] + c[1] + c[2] > 380 ? [110, 110, 120] : [230, 226, 220], 0.55);
        } else if (f === 'seed_texture') {
            if (Math.sin(27 * dx) * Math.sin(27 * dy) * Math.sin(27 * dz) > 0.55) c = mix(c, [255, 190, 186], 0.6);
        } else if (f === 'galaxy') {
            if (hash3(Math.round(dx * 60), Math.round(dy * 60), Math.round(dz * 60)) > 0.985) c = [255, 255, 255];
            else c = mix(c, mix(st.base, [120, 70, 200], 0.6), 0.25 * (0.5 + 0.5 * Math.sin(4 * dx + 3 * Math.sin(3 * dy) - 2 * dz)));
        } else if (f === 'glass_core') c = mix(c, [236, 244, 255], 0.06 + 0.12 * dy * dy);
        else if (f === 'satin') c = mix(c, [128, 128, 128], 0.08);
        // the number disc on both sides
        const cosD = Math.cos(DISC), sinD = Math.sin(DISC);
        for (const side of [1, -1]) {
            if (dx * side > cosD) {
                const ink = n === 8 && st.eightInk ? st.eightInk : (f === 'emissive_ring' ? (n !== 8 ? colour : [240, 244, 255]) : st.ink);
                const ring = st.ring || (f === 'emissive_ring' ? colour : null);
                const d = decal(n, f === 'black_lacquer_gold' ? [14, 14, 16] : st.disc, ink, ring);
                const u = (dz * side / sinD + 1) / 2, v = (1 - dy / sinD) / 2;
                const i = (Math.min(d.S - 1, Math.floor(v * d.S)) * d.S + Math.min(d.S - 1, Math.floor(u * d.S))) * 4;
                c = [d.px[i], d.px[i + 1], d.px[i + 2]];
            }
        }
        return c;
    }

    /** One equirectangular ball texture, 512 × 256 (the game's BallSets/<set>/ball_NN). */
    function ballTexture(n, st) {
        const W = 512, H = 256, c = canvas(W, H), g = c.getContext('2d'), img = g.createImageData(W, H);
        for (let y = 0; y < H; y++) {
            const lat = (0.5 - (y + 0.5) / H) * Math.PI, cl = Math.cos(lat), sl = Math.sin(lat);
            for (let x = 0; x < W; x++) {
                const lon = ((x + 0.5) / W - 0.5) * 2 * Math.PI;
                const col = ballColour(n, st, cl * Math.cos(lon), sl, cl * Math.sin(lon));
                const i = (y * W + x) * 4;
                img.data[i] = col[0]; img.data[i + 1] = col[1]; img.data[i + 2] = col[2]; img.data[i + 3] = 255;
            }
        }
        g.putImageData(img, 0, 0);
        return c;
    }

    /** A lit ball as seen from the front (number towards the viewer, tilted a little), for cards and previews. */
    function drawBall(g, cx, cy, R, n, st) {
        const size = Math.ceil(R * 2), img = g.createImageData(size, size);
        const tilt = 0.35, ct = Math.cos(tilt), stl = Math.sin(tilt);
        const L = [-0.45, 0.6, 0.66]; const ll = Math.hypot(...L); L[0] /= ll; L[1] /= ll; L[2] /= ll;
        for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
            const sx = (x + 0.5 - R) / R, sy = (R - y - 0.5) / R, rr = sx * sx + sy * sy;
            if (rr > 1) continue;
            const sz = Math.sqrt(1 - rr);
            // view: x right, y up, z out of the screen; ball space: dx towards the viewer (number), dz right
            let dx = sz, dy = sy, dz = sx;
            const dy2 = dy * ct - dx * stl, dx2 = dy * stl + dx * ct;
            let col = ballColour(n, st, dx2, dy2, dz);
            const lam = Math.max(0, sx * L[0] + sy * L[1] + sz * L[2]);
            const spec = Math.pow(Math.max(0, 2 * lam * sz - L[2]), 40) * (st.finish === 'satin' ? 0.25 : 0.9);
            const k = 0.28 + 0.8 * lam;
            col = col.map(v => Math.min(255, v * k + 255 * spec));
            const edge = Math.min(1, (1 - Math.sqrt(rr)) * R * 1.2);
            const i = (y * size + x) * 4;
            img.data[i] = col[0]; img.data[i + 1] = col[1]; img.data[i + 2] = col[2]; img.data[i + 3] = 255 * edge;
        }
        const tmp = canvas(size, size); tmp.getContext('2d').putImageData(img, 0, 0);
        g.save(); g.shadowColor = 'rgba(0,0,0,0.55)'; g.shadowBlur = R * 0.5; g.shadowOffsetY = R * 0.18;
        g.drawImage(tmp, cx - R, cy - R); g.restore();
    }

    function ballsArt(id, look, withTextures) {
        const st = ballStyle(look);
        const card = canvas(710, 300), g = card.getContext('2d');
        feltCard(g, 710, 300, '#0B5C41');
        drawBall(g, 229, 150, 76, 8, st);
        [[375, 111, 0], [451, 111, 1], [527, 111, 2], [375, 187, 3], [451, 187, 12], [527, 187, 13]].forEach(([x, y, n]) => drawBall(g, x, y, 30, n, st));
        const minis = [1, 2, 3, 9].map(n => { const m = canvas(69, 71); drawBall(m.getContext('2d'), 34.5, 34, 28, n, st); return m; });
        const textures = withTextures ? Array.from({ length: 16 }, (_, n) => ballTexture(n, st)) : [];
        return { card, art: card, minis, textures };
    }

    // ------------------------------------------------------------------ table

    const RAIL = {
        walnut: [90, 58, 34], walnut_brass: [90, 58, 34], light_oak: [176, 138, 90], white_oak: [216, 198, 166], mahogany: [106, 42, 28],
        ebony: [30, 26, 24], black_lacquer: [20, 20, 22], matte_black: [26, 26, 29], white_marble: [238, 234, 228], black_neon_edge: [15, 15, 22], engraved_gold: [176, 138, 64],
    };
    const RING = { brass: [201, 163, 90], chrome: [214, 220, 228], black: [18, 18, 20], rose_gold: [224, 168, 144], neon: [95, 240, 255] };
    const SIGHT = { pearl: [244, 239, 230], gold: [227, 188, 106], cyan_magenta: [95, 240, 255] };

    function tableArt(id, look) {
        const W = 720, H = 400, card = canvas(W, H), g = card.getContext('2d');
        g.fillStyle = '#0b0b0c'; g.fillRect(0, 0, W, H);
        const rail = RAIL[look.rail] || RAIL.walnut, felt = hex(look.felt, [11, 92, 65]);
        const ring = RING[look.pocketRing] || RING.brass, sight = SIGHT[look.diamonds] || SIGHT.pearl;
        // a slight perspective: the far side narrower
        const T = [[80, 40], [640, 40], [670, 355], [50, 355]];
        const inset = (p, k) => { const cx = 360, cy = 197; return [cx + (p[0] - cx) * k, cy + (p[1] - cy) * k]; };
        function poly(pts) { g.beginPath(); pts.forEach((p, i) => i ? g.lineTo(p[0], p[1]) : g.moveTo(p[0], p[1])); g.closePath(); }
        // the glow round the table: one colour, or two ("#3EE6FF,#FF4FD8") lit from the left and the right
        const glows = String(look.glow || '').split(',').map(c => c.trim()).filter(Boolean).slice(0, 2);
        glows.forEach((c, i) => {
            g.save(); g.shadowColor = css(hex(c), 0.8); g.shadowBlur = 40;
            if (glows.length > 1) g.shadowOffsetX = i ? 14 : -14;
            poly(T); g.fillStyle = css(rail); g.fill(); g.restore();
        });
        poly(T);
        const rg = g.createLinearGradient(0, 40, 0, 355);
        rg.addColorStop(0, css(lighter(rail, 0.18))); rg.addColorStop(1, css(darker(rail, 0.25)));
        g.fillStyle = rg; g.fill();
        if (look.rail === 'black_neon_edge') { g.strokeStyle = '#5ff0ff'; g.lineWidth = 2; g.shadowColor = '#5ff0ff'; g.shadowBlur = 10; poly(T); g.stroke(); g.shadowBlur = 0; }
        if (look.rail === 'walnut_brass' || look.rail === 'engraved_gold') { g.strokeStyle = css(GOLD); g.lineWidth = 2; poly(T.map(p => inset(p, 0.985))); g.stroke(); }
        const F = T.map(p => inset(p, 0.9));
        poly(F);
        const fg = g.createRadialGradient(360, 200, 20, 360, 200, 360);
        fg.addColorStop(0, css(lighter(felt, 0.14))); fg.addColorStop(1, css(darker(felt, 0.3)));
        g.fillStyle = fg; g.fill();
        // felt pattern and emblem
        g.save(); poly(F); g.clip();
        feltPattern(g, look, 360, 197, 520, 280, felt);
        g.restore();
        // cushions
        g.strokeStyle = css(darker(felt, 0.4), 0.9); g.lineWidth = 3; poly(T.map(p => inset(p, 0.88))); g.stroke();
        // pockets
        const pockets = [F[0], [(F[0][0] + F[1][0]) / 2, F[0][1] - 3], F[1], F[2], [(F[2][0] + F[3][0]) / 2, F[2][1] + 3], F[3]];
        pockets.forEach(p => {
            g.beginPath(); g.arc(p[0], p[1], 15, 0, Math.PI * 2); g.fillStyle = '#050505'; g.fill();
            g.strokeStyle = css(ring); g.lineWidth = 3;
            if (look.pocketRing === 'neon') { g.shadowColor = css(ring); g.shadowBlur = 10; }
            g.stroke(); g.shadowBlur = 0;
        });
        // sights on the rails
        for (let i = 1; i < 8; i++) {
            if (i === 4) continue;
            const t = i / 8;
            [[T[0], T[1], -1], [T[3], T[2], 1]].forEach(([a, b]) => {
                const x = a[0] + (b[0] - a[0]) * t, y = (a[1] + b[1]) / 2 + (a === T[0] ? 10 : -10);
                g.fillStyle = look.diamonds === 'cyan_magenta' && i % 2 ? '#ff5fe0' : css(sight);
                g.beginPath(); g.moveTo(x, y - 3); g.lineTo(x + 3, y); g.lineTo(x, y + 3); g.lineTo(x - 3, y); g.fill();
            });
        }
        // a few balls: the rack and the cue ball
        const st = ballStyle({ palette: ['#E8B522', '#1F4FB4', '#C8202C', '#5A2A8A', '#E06A1C', '#1F7A3A', '#7A1E1E', '#F4F0E4'], eight: '#121212' });
        [[232, 182, 1], [232, 198, 2], [218, 190, 8], [246, 190, 3]].forEach(([x, y, n]) => drawBall(g, x, y, 7.5, n, st));
        drawBall(g, 487, 190, 8, 0, st);
        return { card, art: card };
    }

    function feltPattern(g, look, cx, cy, w, h, felt) {
        if (look.feltPattern === 'soft_waves') {
            g.strokeStyle = 'rgba(255,255,255,0.08)'; g.lineWidth = 1.5;
            for (let y = cy - h / 2; y < cy + h / 2; y += 18) { g.beginPath(); for (let x = cx - w / 2; x < cx + w / 2; x += 8) g.lineTo(x, y + 4 * Math.sin(x / 28 + y * 0.13)); g.stroke(); }
        } else if (look.feltPattern === 'carpet_border') {
            g.strokeStyle = 'rgba(238,214,196,0.5)'; g.lineWidth = 5; g.setLineDash([10, 8]);
            g.strokeRect(cx - w * 0.42, cy - h * 0.38, w * 0.84, h * 0.76); g.setLineDash([]);
            for (const [r, a] of [[h * 0.2, 0.25], [h * 0.13, 0.35], [h * 0.07, 0.4]]) {
                g.fillStyle = `rgba(190,60,60,${a})`; g.beginPath(); g.moveTo(cx, cy - r); g.lineTo(cx + r, cy); g.lineTo(cx, cy + r); g.lineTo(cx - r, cy); g.fill();
            }
        } else if (look.feltPattern === 'neon_cushion_glow') {
            g.strokeStyle = 'rgba(95,240,255,0.45)'; g.lineWidth = 3; g.shadowColor = '#5ff0ff'; g.shadowBlur = 12;
            g.strokeRect(cx - w * 0.47, cy - h * 0.45, w * 0.94, h * 0.9); g.shadowBlur = 0;
        }
        if (look.emblem) {
            const gold = look.emblem === 'gold_K_emblem', d = h * 0.32;
            const col = gold ? 'rgba(240,216,150,0.95)' : look.emblem === 'carpet_medallion' ? 'rgba(240,190,180,0.4)' : css(lighter(felt, 0.3), 0.4);
            g.strokeStyle = col; g.fillStyle = col; g.lineWidth = Math.max(2, d / 26);
            g.beginPath(); g.arc(cx, cy, d / 2, 0, Math.PI * 2); g.stroke();
            g.font = `bold ${d * 0.5}px "Playfair Display", Georgia, serif`; g.textAlign = 'center'; g.textBaseline = 'middle';
            g.fillText('K', cx, cy + d * 0.03);
        }
    }

    /** The 3D table's felt for a pattern or an emblem (cosmetics_textures.py felt), turned along the table. */
    function feltTexture(look) {
        if (!look.feltPattern && !look.emblem) return null;
        const FW = 1916, FH = 1000, flat = canvas(FW, FH), g = flat.getContext('2d');
        const felt = hex(look.felt, [11, 92, 65]);
        const lg = g.createRadialGradient(FW / 2, FH / 2, 40, FW / 2, FH / 2, FW * 0.6);
        lg.addColorStop(0, css(mix(felt, [255, 255, 255], 0.1))); lg.addColorStop(1, css(felt));
        g.fillStyle = lg; g.fillRect(0, 0, FW, FH);
        const r = rng('cloth');
        for (let i = 0; i < 60000; i++) { g.fillStyle = r() > 0.5 ? 'rgba(255,255,255,0.03)' : 'rgba(0,0,0,0.05)'; g.fillRect(r() * FW, r() * FH, 2, 2); }
        g.save(); g.translate(FW / 2, FH / 2); g.rotate(Math.PI / 2); g.translate(-FW / 2, -FH / 2);
        g.restore();
        feltPattern(g, look, FW / 2, FH / 2, FW, FH, felt);
        const out = canvas(FH, FW), og = out.getContext('2d');
        og.translate(FH, 0); og.rotate(Math.PI / 2); og.drawImage(flat, 0, 0);
        return out;
    }

    // ------------------------------------------------------------------ effects

    function glow(g, x, y, r, c, a) {
        const gr = g.createRadialGradient(x, y, 0, x, y, r);
        gr.addColorStop(0, css(c, a)); gr.addColorStop(1, css(c, 0));
        g.fillStyle = gr; g.beginPath(); g.arc(x, y, r, 0, Math.PI * 2); g.fill();
    }

    const PLAIN = ballStyle({ palette: [], eight: '#121212' });

    function pocketArt(look) {
        const card = canvas(336, 248), g = card.getContext('2d'), c = hex(look.primary, [255, 194, 74]);
        feltCard(g, 336, 248);
        glow(g, 168, 124, 100, c, 0.85);
        glow(g, 168, 110, 50, lighter(c, 0.6), 0.8);
        g.beginPath(); g.arc(168, 124, 34, 0, Math.PI * 2); g.fillStyle = '#050505'; g.fill();
        g.strokeStyle = css(lighter(c, 0.4)); g.lineWidth = 3; g.stroke();
        return { card, art: card };
    }

    function trailArt(look) {
        const card = canvas(471, 208), g = card.getContext('2d'), c = hex(look.primary, [160, 200, 255]);
        feltCard(g, 471, 208);
        for (const [dy, col, a] of [[-6, c, 0.9], [8, mix(c, [180, 120, 255], 0.5), 0.6]]) {
            const gr = g.createLinearGradient(40, 0, 370, 0);
            gr.addColorStop(0, css(col, 0)); gr.addColorStop(1, css(col, a));
            g.fillStyle = gr; g.beginPath(); g.moveTo(40, 104 + dy); g.lineTo(370, 98 + dy); g.lineTo(370, 110 + dy); g.closePath(); g.fill();
        }
        drawBall(g, 382, 104, 20, 0, PLAIN);
        return { card, art: card };
    }

    function aimArt(look) {
        const card = canvas(471, 208), g = card.getContext('2d'), c = hex(look.primary, [255, 255, 255]);
        feltCard(g, 471, 208);
        g.strokeStyle = css(c); g.lineWidth = 4; g.setLineDash([12, 6]);
        g.beginPath(); g.moveTo(82, 104); g.lineTo(384, 104); g.stroke(); g.setLineDash([]);
        g.beginPath(); g.arc(402, 104, 18, 0, Math.PI * 2); g.lineWidth = 3; g.stroke();
        drawBall(g, 58, 104, 20, 0, PLAIN);
        return { card, art: card };
    }

    function victoryArt(look, id) {
        const card = canvas(740, 300), g = card.getContext('2d'), c = hex(look.primary, GOLD);
        darkCard(g, 740, 300, toHex(c));
        glow(g, 370, 150, 220, c, 0.35);
        const r = rng(id + 'conf');
        for (let i = 0; i < 26; i++) { g.save(); g.translate(370, 150); g.rotate(i / 26 * Math.PI * 2); g.fillStyle = css(lighter(c, 0.3), 0.35); g.fillRect(40, -1.5, 160 + r() * 120, 3); g.restore(); }
        for (let i = 0; i < 90; i++) {
            g.save(); g.translate(r() * 740, r() * 300); g.rotate(r() * 6);
            g.fillStyle = css(r() > 0.5 ? c : lighter(c, 0.5), 0.9); g.fillRect(-4, -2, 8, 4); g.restore();
        }
        g.font = 'bold 54px "Playfair Display", Georgia, serif'; g.textAlign = 'center'; g.textBaseline = 'middle';
        g.fillStyle = css(lighter(c, 0.5)); g.shadowColor = css(c); g.shadowBlur = 20; g.fillText('QƏLƏBƏ', 370, 150);
        return { card, art: card };
    }

    // ------------------------------------------------------------------ frames, nameplates, emotes, avatars

    /** "conic-gradient(from 210deg,#A,#B,#C,#D,#A)" → its colours. */
    function ringColours(ring) {
        const m = String(ring || '').match(/#[0-9a-f]{6}/gi);
        return m && m.length ? m : ['#FCE9B6', '#94672A', '#E3BC6A', '#5E401A', '#FCE9B6'];
    }

    function frameRing(style) {
        const S = 248, c = canvas(S, S), g = c.getContext('2d');
        const cols = ringColours(style.ring), hole = Math.min(0.85, Math.max(0.35, +style.hole || 0.548));
        // The game (Kit.WearFrame) scales the picture so the hole is just inside the avatar disc: the ring itself must be
        // a band just outside the hole, like the drawn frames, not reach the picture's edge (that made it twice the avatar).
        // The hole stands for the chosen width (StudioLooks::HOLES): thin, medium, thick bands.
        const band = hole >= 0.6 ? 0.10 : hole <= 0.5 ? 0.28 : 0.18;
        const inner = S / 2 * hole, outer = Math.min(S / 2 - 2, inner * (1 + band));
        const grad = g.createConicGradient ? g.createConicGradient((210 - 90) * Math.PI / 180, S / 2, S / 2) : null;
        if (grad) cols.forEach((col, i) => grad.addColorStop(i / (cols.length - 1), col));
        g.save(); g.shadowColor = 'rgba(0,0,0,0.5)'; g.shadowBlur = 6;
        g.beginPath(); g.arc(S / 2, S / 2, outer, 0, Math.PI * 2); g.arc(S / 2, S / 2, inner, 0, Math.PI * 2, true);
        g.fillStyle = grad || cols[0]; g.fill('evenodd'); g.restore();
        g.strokeStyle = 'rgba(0,0,0,0.45)'; g.lineWidth = 2;
        g.beginPath(); g.arc(S / 2, S / 2, inner, 0, Math.PI * 2); g.stroke();
        g.strokeStyle = 'rgba(255,255,255,0.25)'; g.beginPath(); g.arc(S / 2, S / 2, outer - 1, 0, Math.PI * 2); g.stroke();
        return c;
    }

    function avatarDisc(g, cx, cy, r, letter) {
        const gr = g.createRadialGradient(cx - r * 0.3, cy - r * 0.35, r * 0.1, cx, cy, r);
        gr.addColorStop(0, '#3d6fd8'); gr.addColorStop(1, '#13306e');
        g.beginPath(); g.arc(cx, cy, r, 0, Math.PI * 2); g.fillStyle = gr; g.fill();
        g.fillStyle = '#f5edde'; g.font = `bold ${r}px "Playfair Display", Georgia, serif`; g.textAlign = 'center'; g.textBaseline = 'middle';
        g.fillText(letter || 'T', cx, cy + r * 0.06);
    }

    function frameArt(style) {
        const ring = frameRing(style), cols = ringColours(style.ring);
        const card = canvas(255, 248), g = card.getContext('2d');
        darkCard(g, 255, 248, cols[2] || cols[0]);
        glow(g, 127, 124, 120, hex(cols[0]), 0.35);
        const hole = +style.hole || 0.548;
        avatarDisc(g, 127.5, 124, 124 * 0.86 * hole + 4, 'T');
        g.drawImage(ring, 127.5 - 124 * 0.86, 124 - 124 * 0.86, 248 * 0.86, 248 * 0.86);
        return { card, art: ring };
    }

    function nameArt(style, sample) {
        const card = canvas(471, 220), g = card.getContext('2d');
        darkCard(g, 471, 220, style.titleColor || '#E3BC6A');
        const serif = /playfair/i.test(style.font || '');
        const weight = style.weight || '700';
        g.font = `${style.italic ? 'italic ' : ''}${weight} 52px ${serif ? '"Playfair Display", Georgia, serif' : 'Inter, "Helvetica Neue", Arial, sans-serif'}`;
        g.textAlign = 'center'; g.textBaseline = 'middle';
        if (style.shadow && style.shadow !== 'none') { g.shadowColor = css(hex(style.shadow), 0.9); g.shadowBlur = 16; }
        if (style.gradient) {
            const gr = g.createLinearGradient(0, 80, 0, 130);
            gr.addColorStop(0, '#FCE9B6'); gr.addColorStop(0.55, '#E3BC6A'); gr.addColorStop(1, '#94672A');
            g.fillStyle = gr;
        } else g.fillStyle = css(hex(style.color, [245, 237, 222]));
        g.fillText(sample || 'Toğrul', 235, 100);
        g.shadowBlur = 0;
        if (style.title) {
            g.font = '700 17px Inter, "Helvetica Neue", Arial, sans-serif';
            g.fillStyle = css(hex(style.titleColor, [159, 152, 139]));
            const t = String(style.title).toLocaleUpperCase('az');
            if ('letterSpacing' in g) g.letterSpacing = '4px';
            g.fillText(t, 235, 150);
            if ('letterSpacing' in g) g.letterSpacing = '0px';
        }
        return { card, art: card };
    }

    function emoteIcon(style, symbol) {
        // round like the in-game balloon: a disc in the balloon colour, the corners stay transparent (no square)
        const c = canvas(60, 60), g = c.getContext('2d');
        g.beginPath(); g.arc(30, 30, 30, 0, Math.PI * 2); g.fillStyle = css(hex(style.bubble, [28, 28, 34])); g.fill();
        const bg = String(style.iconBg || '');
        const a = /rgba\([^)]*,\s*([\d.]+)\)/.exec(bg);
        g.beginPath(); g.arc(30, 30, 26, 0, Math.PI * 2); g.fillStyle = css(hex(bg, [227, 188, 106]), a ? +a[1] : 1); g.fill();
        g.font = '30px "Apple Color Emoji","Segoe UI Emoji","Noto Color Emoji",sans-serif';
        g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillStyle = css(hex(style.icon, [240, 206, 131]));
        g.fillText(symbol || '🎱', 30, 32);
        return c;
    }

    function emoteArt(style, symbol, phrase) {
        const icon = emoteIcon(style, symbol);
        // a preview only: the bubble as the match shows it
        const card = canvas(300, 90), g = card.getContext('2d');
        g.fillStyle = '#0b0b0c'; g.fillRect(0, 0, 300, 90);
        roundRect(g, 10, 15, 280, 60, 30); g.fillStyle = css(hex(style.bubble, [28, 28, 34])); g.fill();
        g.strokeStyle = 'rgba(255,236,200,0.12)'; g.stroke();
        g.save(); roundRect(g, 18, 22, 46, 46, 23); g.clip(); g.drawImage(icon, 18, 22, 46, 46); g.restore();
        g.font = '600 19px Inter, "Helvetica Neue", Arial, sans-serif'; g.fillStyle = css(hex(style.text, [245, 237, 222]));
        g.textBaseline = 'middle'; g.fillText(phrase || 'Əla zərbə!', 76, 46);
        return { card, art: icon, iconOnly: true };
    }

    // ------------------------------------------------------------------ public

    function make(type, id, look, style, opts) {
        look = look || {}; style = style || {}; opts = opts || {};
        id = id || 'new_item';
        switch (type) {
            case 'cue': return cueArt(id, look);
            case 'ball_set': return ballsArt(id, look, !!opts.textures);
            case 'table': return tableArt(id, look);
            case 'pocket_effect': return pocketArt(look);
            case 'break_trail': return trailArt(look);
            case 'aim_line_style': return aimArt(look);
            case 'victory_effect': return victoryArt(look, id);
            case 'avatar_frame': return frameArt(style);
            case 'nameplate': return nameArt(style, opts.sample);
            case 'emote': return emoteArt(style, opts.symbol, opts.phrase);
            default: return null;   // avatar pictures and room decor are uploaded pictures
        }
    }

    const png = c => c.toDataURL('image/png');
    const jpg = c => c.toDataURL('image/jpeg', 0.92);

    /** Every picture the game needs for this item: { "<content path>": dataURL }. */
    function files(type, id, look, style, opts) {
        const a = make(type, id, look, style, Object.assign({}, opts, { textures: true }));
        if (!a) return {};
        const out = {};
        if (type === 'cue') {
            out[`DesignArt/${id}.png`] = png(a.art);
            out[`DesignArt/card-${id}.png`] = png(a.card);
            out[`CueSkins/${id}.png`] = png(a.skin);
        } else if (type === 'ball_set') {
            out[`DesignArt/card-${id}.jpg`] = jpg(a.card);
            out[`DesignArt/${id}.jpg`] = jpg(a.card);
            a.minis.forEach((m, i) => { out[`DesignArt/${id}-mini${i}.png`] = png(m); });
            a.textures.forEach((t, n) => { out[`BallSets/${id}/ball_${String(n).padStart(2, '0')}.jpg`] = jpg(t); });
        } else if (type === 'avatar_frame') {
            out[`DesignArt/${id}.png`] = png(a.art);
            out[`DesignArt/card-${id}.png`] = png(a.card);
        } else if (type === 'emote') {
            out[`DesignArt/${id}.png`] = png(a.art);
        } else {
            out[`DesignArt/card-${id}.jpg`] = jpg(a.card);
            out[`DesignArt/${id}.jpg`] = jpg(a.art);
            if (type === 'table') { const f = feltTexture(look); if (f) out[`Felts/${id}.jpg`] = jpg(f); }
        }
        return out;
    }

    /** Fills a preview box: the store card big, plus the extra views a type has (the whole ball set, the cue's skin). */
    function preview(el, type, id, look, style, opts) {
        if (!el) return;
        el.innerHTML = '';
        const a = make(type, id, look, style, opts || {});
        if (!a) return false;
        const add = (c, cls) => { c.className = cls || 'kiy-art-img'; el.appendChild(c); };
        add(a.card, 'kiy-art-card' + (type === 'cue' ? ' is-cue' : ''));
        if (type === 'ball_set') {
            const row = canvas(16 * 44, 48), g = row.getContext('2d'), st = ballStyle(look);
            g.fillStyle = '#0d3d2c'; g.fillRect(0, 0, row.width, row.height);
            for (let n = 0; n < 16; n++) drawBall(g, 22 + n * 44, 24, 19, n, st);
            add(row, 'kiy-art-row');
        }
        if (type === 'avatar_frame') add(frameRing(style), 'kiy-art-frame');
        return true;
    }

    window.KiyArt = { files, preview, make, hex: c => toHex(hex(c)), ringColours };
})();
