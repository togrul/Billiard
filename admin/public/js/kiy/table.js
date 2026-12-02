/*
 * Kiy admin: top-down pool table renderer + the replay viewer and live table (Alpine components).
 * Plain canvas, no build step. Data never comes from the game server directly: the page hands us
 * an authenticated panel URL (/admin/kiy/...) that proxies to the Admin API with the token server-side.
 *
 * Table coordinates (docs/ADMIN_API.md): millimetres from the table centre, +x right, +y towards the top cushion.
 */
(function () {
    'use strict';

    // the game's "classic" ball set (tools/gen_ball_textures.py)
    const BALL = { 1: '#f7be14', 2: '#184cbe', 3: '#d62422', 4: '#682c96', 5: '#f07016', 6: '#128046', 7: '#801e24', 8: '#121214' };
    const IVORY = '#f6f1e2';
    const INK = '#101012';

    // snooker: 1..15 reds, 16..21 yellow, green, brown, blue, pink, black (the game's "snooker" set)
    const SNOOKER = { 16: '#f4cc22', 17: '#12703e', 18: '#703e1e', 19: '#1a48b0', 20: '#ee80a0', 21: '#121214' };
    let GAME = '8ball';   // the game on the table being drawn (set from the replay or live response)
    const setGame = (g) => { GAME = g || '8ball'; };
    const striped = (n) => (GAME === '8ball' || GAME === '9ball') && n >= 9 && n <= 15;

    const ballColor = (n) => {
        if (n === 0) return IVORY;
        if (GAME === 'snooker') return SNOOKER[n] || '#ba141c';
        if (GAME === 'pyramid') return IVORY;
        return BALL[n <= 8 ? n : n - 8];
    };

    const DEFAULT_TABLE = { halfWidth: 635, halfLength: 1270, ballRadius: 29, pockets: [] };

    function defaultPockets(t) {
        const W = t.halfWidth, L = t.halfLength;
        const c = t.ballRadius * 2.05, m = t.ballRadius * 1.85;
        return [
            { x: -W - 20, y: -L - 20, r: c }, { x: W + 20, y: -L - 20, r: c },
            { x: -W - 20, y: L + 20, r: c }, { x: W + 20, y: L + 20, r: c },
            { x: -W - 28, y: 0, r: m }, { x: W + 28, y: 0, r: m },
        ];
    }

    /** Draws a table and balls onto a canvas; handles size, device pixel ratio and orientation. */
    class TableView {
        constructor(canvas, table, orientation) {
            this.canvas = canvas;
            this.ctx = canvas.getContext('2d');
            this.orientation = orientation || 'landscape';
            this.setTable(table);
            this.ro = new ResizeObserver(() => this.resize());
            this.ro.observe(canvas.parentElement);
            this.resize();
        }

        setTable(table) {
            const t = Object.assign({}, DEFAULT_TABLE, table || {});
            if (!Array.isArray(t.pockets) || t.pockets.length === 0) t.pockets = defaultPockets(t);
            this.t = t;
            this.segs = Array.isArray(t.cushions) ? t.cushions.filter((c) => c && isFinite(c.ax) && isFinite(c.by)) : [];
            // the rubber band must reach past the deepest pocket jaw
            let over = 0;
            for (const c of this.segs) {
                over = Math.max(over, Math.abs(c.ay) - t.halfLength, Math.abs(c.by) - t.halfLength, Math.abs(c.ax) - t.halfWidth, Math.abs(c.bx) - t.halfWidth);
            }
            this.cushion = Math.max(t.ballRadius * 1.25, over + 8);
            this.wood = t.ballRadius * 2.4;
            this.bg = null;
        }

        setOrientation(o) {
            this.orientation = o;
            this.resize();
        }

        destroy() {
            this.ro.disconnect();
        }

        // half extents of everything drawn, in mm
        extent() {
            const e = this.cushion + this.wood;
            return { x: this.t.halfWidth + e, y: this.t.halfLength + e };
        }

        resize() {
            const parent = this.canvas.parentElement;
            const ext = this.extent();
            const land = this.orientation === 'landscape';
            const worldW = 2 * (land ? ext.y : ext.x), worldH = 2 * (land ? ext.x : ext.y);
            let cssW = Math.max(200, parent.clientWidth);
            let cssH = cssW * worldH / worldW;
            const maxH = Math.max(260, window.innerHeight * (land ? 0.62 : 0.78));
            if (cssH > maxH) { cssH = maxH; cssW = cssH * worldW / worldH; }
            const dpr = window.devicePixelRatio || 1;
            this.cssW = cssW; this.cssH = cssH; this.dpr = dpr;
            this.canvas.style.width = cssW + 'px';
            this.canvas.style.height = cssH + 'px';
            this.canvas.width = Math.round(cssW * dpr);
            this.canvas.height = Math.round(cssH * dpr);
            this.s = cssW / worldW;
            this.bg = null;
            if (this.last) this.draw(this.last);
        }

        // table mm -> css px
        P(x, y) {
            const cx = this.cssW / 2, cy = this.cssH / 2, s = this.s;
            return this.orientation === 'landscape' ? [cx + y * s, cy + x * s] : [cx + x * s, cy - y * s];
        }

        rect(x0, y0, x1, y1) {
            const a = this.P(x0, y0), b = this.P(x1, y1);
            return [Math.min(a[0], b[0]), Math.min(a[1], b[1]), Math.abs(a[0] - b[0]), Math.abs(a[1] - b[1])];
        }

        roundRect(ctx, x, y, w, h, r) {
            ctx.beginPath();
            ctx.moveTo(x + r, y);
            ctx.arcTo(x + w, y, x + w, y + h, r);
            ctx.arcTo(x + w, y + h, x, y + h, r);
            ctx.arcTo(x, y + h, x, y, r);
            ctx.arcTo(x, y, x + w, y, r);
            ctx.closePath();
        }

        background() {
            if (this.bg) return this.bg;
            const c = document.createElement('canvas');
            c.width = this.canvas.width; c.height = this.canvas.height;
            const ctx = c.getContext('2d');
            ctx.scale(this.dpr, this.dpr);
            const t = this.t, W = t.halfWidth, L = t.halfLength, s = this.s;
            const cu = this.cushion, wd = this.wood;

            // wooden rail
            let [x, y, w, h] = this.rect(-W - cu - wd, -L - cu - wd, W + cu + wd, L + cu + wd);
            const wg = ctx.createLinearGradient(x, y, x + w, y + h);
            wg.addColorStop(0, '#5b3518'); wg.addColorStop(0.5, '#7a4a22'); wg.addColorStop(1, '#4a2a12');
            ctx.fillStyle = wg;
            this.roundRect(ctx, x, y, w, h, wd * s * 0.7);
            ctx.fill();
            ctx.strokeStyle = 'rgba(0,0,0,.5)'; ctx.lineWidth = 1; ctx.stroke();

            if (this.segs.length) {
                // cloth under the whole cushion band (pocket mouths stay cloth), then each cushion piece from its nose segment
                [x, y, w, h] = this.rect(-W - cu, -L - cu, W + cu, L + cu);
                ctx.fillStyle = '#0d6f48';
                ctx.fillRect(x, y, w, h);
                for (const c of this.segs) {
                    const mx = (c.ax + c.bx) / 2, my = (c.ay + c.by) / 2;
                    const horizontal = Math.abs(my) / L > Math.abs(mx) / W;
                    const q = horizontal
                        ? [[c.ax, c.ay], [c.bx, c.by], [c.bx, Math.sign(my) * (L + cu)], [c.ax, Math.sign(my) * (L + cu)]]
                        : [[c.ax, c.ay], [c.bx, c.by], [Math.sign(mx) * (W + cu), c.by], [Math.sign(mx) * (W + cu), c.ay]];
                    ctx.fillStyle = '#0a5536';
                    ctx.beginPath();
                    q.forEach((pt, i) => { const p = this.P(pt[0], pt[1]); i ? ctx.lineTo(p[0], p[1]) : ctx.moveTo(p[0], p[1]); });
                    ctx.closePath(); ctx.fill();
                }
                ctx.strokeStyle = 'rgba(160,230,190,.35)'; ctx.lineWidth = 1.2; ctx.lineCap = 'round';
                for (const c of this.segs) {
                    const a = this.P(c.ax, c.ay), b = this.P(c.bx, c.by);
                    ctx.beginPath(); ctx.moveTo(a[0], a[1]); ctx.lineTo(b[0], b[1]); ctx.stroke();
                }
                // cloth inside the noses
                [x, y, w, h] = this.rect(-W, -L, W, L);
                const cg = ctx.createRadialGradient(x + w / 2, y + h / 2, 0, x + w / 2, y + h / 2, Math.max(w, h) * 0.7);
                cg.addColorStop(0, '#16875a'); cg.addColorStop(1, '#0d6f48');
                ctx.fillStyle = cg;
                ctx.fillRect(x, y, w, h);
            } else {
                // no cushion geometry: plain rubber band and cloth
                [x, y, w, h] = this.rect(-W - cu, -L - cu, W + cu, L + cu);
                ctx.fillStyle = '#0b5a3a';
                ctx.fillRect(x, y, w, h);
                [x, y, w, h] = this.rect(-W, -L, W, L);
                const cg = ctx.createRadialGradient(x + w / 2, y + h / 2, 0, x + w / 2, y + h / 2, Math.max(w, h) * 0.7);
                cg.addColorStop(0, '#16875a'); cg.addColorStop(1, '#0c6a45');
                ctx.fillStyle = cg;
                ctx.fillRect(x, y, w, h);
                ctx.strokeStyle = 'rgba(0,0,0,.35)'; ctx.lineWidth = 2; ctx.strokeRect(x, y, w, h);
            }

            // head string, kitchen and spots
            ctx.strokeStyle = 'rgba(255,255,255,.14)'; ctx.lineWidth = 1;
            ctx.setLineDash([4, 4]);
            ctx.beginPath();
            const h1 = this.P(-W, -L / 2), h2 = this.P(W, -L / 2);
            ctx.moveTo(h1[0], h1[1]); ctx.lineTo(h2[0], h2[1]); ctx.stroke();
            ctx.setLineDash([]);
            ctx.fillStyle = 'rgba(255,255,255,.3)';
            for (const sp of [[0, L / 2], [0, -L / 2], [0, 0]]) {
                const p = this.P(sp[0], sp[1]);
                ctx.beginPath(); ctx.arc(p[0], p[1], Math.max(1.5, 4 * s), 0, Math.PI * 2); ctx.fill();
            }

            // diamonds on the rail
            ctx.fillStyle = '#e9d9a6';
            const mid = cu + wd / 2;
            for (let k = 1; k < 8; k++) {
                if (k === 4) continue;
                const yy = -L + k * (2 * L / 8);
                for (const xx of [-W - mid, W + mid]) { const p = this.P(xx, yy); this.diamond(ctx, p, Math.max(2, 9 * s)); }
            }
            for (let k = 1; k < 4; k++) {
                const xx = -W + k * (2 * W / 4);
                for (const yy of [-L - mid, L + mid]) { const p = this.P(xx, yy); this.diamond(ctx, p, Math.max(2, 9 * s)); }
            }

            // pockets
            for (const pk of t.pockets) {
                const p = this.P(pk.x, pk.y), r = pk.r * s;
                ctx.fillStyle = '#2a1a0c';
                ctx.beginPath(); ctx.arc(p[0], p[1], r * 1.18, 0, Math.PI * 2); ctx.fill();
                const pg = ctx.createRadialGradient(p[0], p[1], r * 0.1, p[0], p[1], r);
                pg.addColorStop(0, '#000'); pg.addColorStop(1, '#141414');
                ctx.fillStyle = pg;
                ctx.beginPath(); ctx.arc(p[0], p[1], r, 0, Math.PI * 2); ctx.fill();
            }

            this.bg = c;
            return c;
        }

        diamond(ctx, p, r) {
            ctx.beginPath();
            ctx.moveTo(p[0], p[1] - r); ctx.lineTo(p[0] + r * 0.6, p[1]); ctx.lineTo(p[0], p[1] + r); ctx.lineTo(p[0] - r * 0.6, p[1]);
            ctx.closePath(); ctx.fill();
        }

        ball(ctx, n, x, y, ghost) {
            const p = this.P(x, y), r = this.t.ballRadius * this.s;
            ctx.save();
            if (ghost) ctx.globalAlpha = 0.45;
            // shadow
            ctx.fillStyle = 'rgba(0,0,0,.35)';
            ctx.beginPath(); ctx.arc(p[0] + r * 0.18, p[1] + r * 0.22, r, 0, Math.PI * 2); ctx.fill();

            ctx.beginPath(); ctx.arc(p[0], p[1], r, 0, Math.PI * 2); ctx.closePath();
            const stripe = striped(n);
            ctx.fillStyle = stripe ? IVORY : ballColor(n);
            ctx.fill();
            if (stripe) {
                ctx.save();
                ctx.clip();
                ctx.fillStyle = ballColor(n);
                ctx.fillRect(p[0] - r, p[1] - r * 0.56, 2 * r, r * 1.12);
                ctx.restore();
            }
            if (n === 0) {   // cue ball dot
                ctx.fillStyle = '#c81e22';
                ctx.beginPath(); ctx.arc(p[0] + r * 0.32, p[1] - r * 0.1, Math.max(1, r * 0.13), 0, Math.PI * 2); ctx.fill();
            }
            // number disc
            if (n > 0 && r >= 6) {
                ctx.fillStyle = IVORY;
                ctx.beginPath(); ctx.arc(p[0], p[1], r * 0.5, 0, Math.PI * 2); ctx.fill();
                ctx.fillStyle = INK;
                ctx.font = '700 ' + Math.max(7, r * (n >= 10 ? 0.6 : 0.68)) + 'px ui-sans-serif, system-ui, sans-serif';
                ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
                ctx.fillText(String(n), p[0], p[1] + r * 0.04);
            }
            // highlight
            const hg = ctx.createRadialGradient(p[0] - r * 0.4, p[1] - r * 0.45, r * 0.05, p[0] - r * 0.2, p[1] - r * 0.2, r * 1.1);
            hg.addColorStop(0, 'rgba(255,255,255,.55)'); hg.addColorStop(0.35, 'rgba(255,255,255,.06)'); hg.addColorStop(1, 'rgba(0,0,0,.28)');
            ctx.fillStyle = hg;
            ctx.beginPath(); ctx.arc(p[0], p[1], r, 0, Math.PI * 2); ctx.fill();
            ctx.strokeStyle = 'rgba(0,0,0,.45)'; ctx.lineWidth = 0.75; ctx.stroke();
            ctx.restore();
        }

        /** Where a ray from (x,y) along `angle` meets the cushion line a ball centre can reach. */
        rayToRail(x, y, angle) {
            const dx = Math.cos(angle), dy = Math.sin(angle);
            const lim = [this.t.halfWidth - this.t.ballRadius, this.t.halfLength - this.t.ballRadius];
            let best = 1e9;
            if (dx > 1e-9) best = Math.min(best, (lim[0] - x) / dx);
            if (dx < -1e-9) best = Math.min(best, (-lim[0] - x) / dx);
            if (dy > 1e-9) best = Math.min(best, (lim[1] - y) / dy);
            if (dy < -1e-9) best = Math.min(best, (-lim[1] - y) / dy);
            best = Math.max(0, Math.min(best, 4 * this.t.halfLength));
            return [x + dx * best, y + dy * best];
        }

        /**
         * state: { balls: [[x,y]|null ×16], trails: [[ [x,y], … ] per ball]|null, aim: {x, y, angle, power}|null,
         *          place: {x,y}|null (ball-in-hand spot), dim: bool }
         */
        draw(state) {
            this.last = state;
            const ctx = this.ctx;
            ctx.setTransform(1, 0, 0, 1, 0, 0);
            ctx.clearRect(0, 0, this.canvas.width, this.canvas.height);
            ctx.drawImage(this.background(), 0, 0);
            ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
            const r = this.t.ballRadius * this.s;

            if (state.trails) {
                ctx.lineCap = 'round'; ctx.lineJoin = 'round';
                state.trails.forEach((pts, n) => {
                    if (!pts || pts.length < 2) return;
                    ctx.strokeStyle = n === 0 ? 'rgba(255,255,255,.55)' : ballColor(n);
                    ctx.globalAlpha = n === 0 ? 1 : 0.55;
                    ctx.lineWidth = Math.max(1, r * 0.22);
                    ctx.beginPath();
                    pts.forEach((q, i) => { const p = this.P(q[0], q[1]); i ? ctx.lineTo(p[0], p[1]) : ctx.moveTo(p[0], p[1]); });
                    ctx.stroke();
                });
                ctx.globalAlpha = 1;
            }

            if (state.place) {
                const p = this.P(state.place.x, state.place.y);
                ctx.strokeStyle = 'rgba(212,168,75,.9)'; ctx.setLineDash([3, 3]); ctx.lineWidth = 1.5;
                ctx.beginPath(); ctx.arc(p[0], p[1], r * 1.6, 0, Math.PI * 2); ctx.stroke(); ctx.setLineDash([]);
            }

            if (state.aim) {
                const a = state.aim;
                const end = this.rayToRail(a.x, a.y, a.angle);
                const p0 = this.P(a.x, a.y), p1 = this.P(end[0], end[1]);
                ctx.strokeStyle = 'rgba(255,255,255,.8)'; ctx.lineWidth = 1.5; ctx.setLineDash([6, 5]);
                ctx.beginPath(); ctx.moveTo(p0[0], p0[1]); ctx.lineTo(p1[0], p1[1]); ctx.stroke(); ctx.setLineDash([]);
                ctx.strokeStyle = 'rgba(255,255,255,.6)';
                ctx.beginPath(); ctx.arc(p1[0], p1[1], r, 0, Math.PI * 2); ctx.stroke();
                // cue stick behind the ball, pulled back by power
                const back = this.t.ballRadius * (1.4 + 4 * Math.min(1, (a.power || 0) / 1000));
                const len = this.t.halfLength * 1.1;
                const dx = -Math.cos(a.angle), dy = -Math.sin(a.angle);
                const c0 = this.P(a.x + dx * back, a.y + dy * back), c1 = this.P(a.x + dx * (back + len), a.y + dy * (back + len));
                const sg = ctx.createLinearGradient(c0[0], c0[1], c1[0], c1[1]);
                sg.addColorStop(0, '#f0e6cc'); sg.addColorStop(0.03, '#2a6fc9'); sg.addColorStop(0.05, '#e8d3a0'); sg.addColorStop(0.7, '#b07a3a'); sg.addColorStop(1, '#2b1a0c');
                ctx.strokeStyle = sg; ctx.lineCap = 'round'; ctx.lineWidth = Math.max(2, r * 0.5);
                ctx.beginPath(); ctx.moveTo(c0[0], c0[1]); ctx.lineTo(c1[0], c1[1]); ctx.stroke();
            }

            (state.balls || []).forEach((b, n) => { if (b && n !== 0) this.ball(ctx, n, b[0], b[1], state.dim); });
            const cue = (state.balls || [])[0];
            if (cue) this.ball(ctx, 0, cue[0], cue[1], state.dim);

            if (state.dim) {
                ctx.fillStyle = 'rgba(0,0,0,.35)';
                ctx.fillRect(0, 0, this.cssW, this.cssH);
            }
        }
    }

    // ----------------------------------------------------------------- shared helpers

    const LABELS = {
        kind: { shot: 'Zərbə', timeout: 'Vaxt bitdi', resign: 'Təslim oldu' },
        foul: { none: '', scratch: 'Ağ top düşdü', nohit: 'Heç bir topa dəymədi', wrongball: 'İlk dəyən top yanlışdır', norail: 'Bortsuz zərbə', timeout: 'Vaxt bitdi', wrongpot: 'Hədəf olmayan top düşdü' },
        group: { None: 'Açıq', Solids: 'Dolu (1–7)', Stripes: 'Zolaqlı (9–15)' },
    };

    function groupLabel(g) { return LABELS.group[g] ?? (g || '—'); }
    function foulLabel(f) { if (!f) return ''; const k = String(f).toLowerCase(); return k === 'none' ? '' : (LABELS.foul[k] ?? f); }

    /** CSS background for a small ball chip (stripe = band). */
    function chipStyle(n) {
        const c = ballColor(n);
        if (striped(n)) return 'background: linear-gradient(180deg, ' + IVORY + ' 0 24%, ' + c + ' 24% 76%, ' + IVORY + ' 76%)';
        return 'background:' + c + (n === 8 || n === 0 ? '' : '') + (n === 0 ? ';color:' + INK : '');
    }

    async function fetchJson(url) {
        const res = await fetch(url, { headers: { Accept: 'application/json', 'X-Requested-With': 'XMLHttpRequest' }, credentials: 'same-origin', cache: 'no-store' });
        let body = null;
        try { body = await res.json(); } catch (e) { /* not JSON (e.g. a login redirect) */ }
        if (!res.ok || body === null) {
            const err = new Error((body && body.error) || (res.status === 401 || res.redirected ? 'Sessiya bitib: səhifəni yeniləyib yenidən daxil olun.' : 'Cavab oxunmadı (HTTP ' + res.status + ').'));
            err.status = res.status;
            throw err;
        }
        return body;
    }

    function readOrientation() {
        try { return localStorage.getItem('kiy.table.orientation') || 'landscape'; } catch (e) { return 'landscape'; }
    }
    function saveOrientation(o) {
        try { localStorage.setItem('kiy.table.orientation', o); } catch (e) { /* private mode */ }
    }

    window.KiyTable = { TableView, ballColor, setGame, chipStyle, groupLabel, foulLabel, LABELS, fetchJson };

    // ----------------------------------------------------------------- Alpine components

    // Loaded only on the pages that draw a table (@assets in match-view / live-room): on a full load this runs before
    // Alpine starts, after an SPA navigation Alpine is already running, so register at once then.
    const registerComponents = () => {
        /**
         * Replay viewer: <div x-data="kiyReplay({ url })">. The replay JSON stays outside Alpine's reactivity
         * (it can hold hundreds of thousands of numbers); only small view state is reactive.
         */
        window.Alpine.data('kiyReplay', (cfg) => {
            let data = null, view = null, raf = 0, last = 0, acc = 0, hold = 0;
            let frames = [], offsets = [];

            return {
                loading: true, error: null, valid: true, mismatchAt: -1, fps: 30,
                players: [], shots: [], step: 0, frame: 0, pos: 0, total: 1,
                playing: false, speed: 1, trails: true, orientation: readOrientation(),
                info: null,

                async init() {
                    try {
                        data = await fetchJson(cfg.url);
                    } catch (e) {
                        this.error = e.message; this.loading = false; return;
                    }
                    this.setup();
                    this.loading = false;
                    await this.$nextTick();
                    setGame(data.game);
                    view = new TableView(this.$refs.canvas, data.table, this.orientation);
                    this.go(0, 0);
                    raf = requestAnimationFrame((t) => this.tick(t));
                },

                destroy() {
                    cancelAnimationFrame(raf);
                    if (view) view.destroy();
                },

                setup() {
                    this.fps = data.fps > 0 ? data.fps : 30;
                    this.valid = data.valid !== false;
                    this.mismatchAt = typeof data.mismatchAt === 'number' ? data.mismatchAt : -1;
                    this.players = (data.players || [null, null]).map((p) => (p && p.name) ? p.name : 'Bot');
                    const steps = data.steps || [];
                    let prev = data.start || [];
                    frames = []; offsets = [];
                    let total = 0;
                    steps.forEach((s, i) => {
                        const f = Array.isArray(s.frames) && s.frames.length ? s.frames : [prev];
                        frames.push(f);
                        offsets.push(total);
                        total += f.length;
                        prev = f[f.length - 1];
                    });
                    if (steps.length === 0) { frames.push([data.start || []]); offsets.push(0); total = 1; }
                    this.total = total;
                    this.shots = steps.map((s, i) => ({
                        i,
                        n: (typeof s.i === 'number' ? s.i : i) + 1,
                        by: s.by,
                        name: this.players[s.by] ?? '—',
                        kind: s.kind,
                        kindLabel: LABELS.kind[s.kind] ?? s.kind,
                        potted: s.potted || [],
                        foul: foulLabel(s.foul),
                        kept: !!s.keptTurn,
                        winner: typeof s.winner === 'number' ? s.winner : -1,
                        bad: !this.valid && this.mismatchAt >= 0 && i >= this.mismatchAt,
                    }));
                },

                stepData(i) { return (data && data.steps && data.steps[i]) || null; },

                // jump to a shot (and a frame inside it)
                go(step, frame) {
                    const n = frames.length;
                    step = Math.max(0, Math.min(n - 1, step));
                    frame = Math.max(0, Math.min(frames[step].length - 1, frame || 0));
                    const changed = step !== this.step || !this.info;
                    this.step = step; this.frame = frame;
                    this.pos = offsets[step] + frame;
                    if (changed) this.describe();
                    this.render();
                    if (changed) this.$nextTick(() => {
                        const el = this.$refs.list && this.$refs.list.querySelector('[data-step="' + step + '"]');
                        if (el) el.scrollIntoView({ block: 'nearest' });
                    });
                },

                seek(pos) {
                    pos = Math.max(0, Math.min(this.total - 1, parseInt(pos, 10) || 0));
                    let s = 0;
                    while (s + 1 < offsets.length && offsets[s + 1] <= pos) s++;
                    hold = 0;
                    this.go(s, pos - offsets[s]);
                },

                prev() { hold = 0; this.go(this.frame > 0 ? this.step : this.step - 1, 0); },
                next() { hold = this.playing ? 0.7 : 0; this.go(this.step + 1, 0); },
                toggle() {
                    if (!this.playing && this.step === frames.length - 1 && this.frame === frames[this.step].length - 1) this.go(0, 0);
                    this.playing = !this.playing;
                    if (this.playing && this.frame === 0) hold = 0.7;
                },
                setSpeed(s) { this.speed = s; },
                rotate() {
                    this.orientation = this.orientation === 'landscape' ? 'portrait' : 'landscape';
                    saveOrientation(this.orientation);
                    if (view) view.setOrientation(this.orientation);
                },
                toggleTrails() { this.trails = !this.trails; this.render(); },

                tick(ts) {
                    const dt = last ? Math.min(0.1, (ts - last) / 1000) : 0;
                    last = ts;
                    if (this.playing) {
                        if (hold > 0) {
                            hold -= dt * this.speed;
                        } else {
                            acc += dt * this.speed * this.fps;
                            let step = this.step, frame = this.frame, moved = false;
                            while (acc >= 1) {
                                acc -= 1;
                                if (frame + 1 < frames[step].length) { frame++; moved = true; continue; }
                                if (step + 1 < frames.length) { step++; frame = 0; moved = true; hold = 0.7; acc = 0; break; }
                                this.playing = false; acc = 0; break;
                            }
                            if (moved) this.go(step, frame);
                        }
                    } else {
                        acc = 0;
                    }
                    raf = requestAnimationFrame((t) => this.tick(t));
                },

                describe() {
                    const s = this.stepData(this.step);
                    if (!s) { this.info = { empty: true }; return; }
                    const sh = s.shot || null;
                    const events = (s.events || []).slice().sort((a, b) => a.t - b.t);
                    const first = events.find((e) => e.type === 'ball' && (e.a === 0 || e.b === 0));
                    const firstBall = first ? (first.a === 0 ? first.b : first.a) : null;
                    const deg = sh ? ((sh.angle * 180 / Math.PI) % 360 + 360) % 360 : null;
                    this.info = {
                        n: (typeof s.i === 'number' ? s.i : this.step) + 1,
                        count: frames.length,
                        by: s.by,
                        name: this.players[s.by] ?? '—',
                        kind: LABELS.kind[s.kind] ?? s.kind,
                        isShot: s.kind === 'shot' && !!sh,
                        angle: deg === null ? '—' : deg.toFixed(1) + '°',
                        power: sh ? Math.round(sh.power) : 0,
                        powerPct: sh ? Math.max(0, Math.min(100, sh.power / 10)) : 0,
                        spinX: sh ? sh.spinX : 0,
                        spinY: sh ? sh.spinY : 0,
                        // dot position inside the 0..100% box: +x right, +y up (top spin)
                        spinLeft: sh ? 50 + 42 * Math.max(-1, Math.min(1, sh.spinX / 1000)) : 50,
                        spinTop: sh ? 50 - 42 * Math.max(-1, Math.min(1, sh.spinY / 1000)) : 50,
                        place: s.placeCue ? Math.round(s.placeCue.x) + ', ' + Math.round(s.placeCue.y) + ' mm' : null,
                        potted: s.potted || [],
                        foul: foulLabel(s.foul),
                        kept: !!s.keptTurn,
                        turnAfter: this.players[s.turnAfter] ?? '—',
                        groups: (s.groups || ['None', 'None']).map(groupLabel),
                        winner: typeof s.winner === 'number' && s.winner >= 0 ? (this.players[s.winner] ?? '—') : null,
                        firstBall,
                        cushions: events.filter((e) => e.type === 'cushion').length,
                        duration: ((frames[this.step].length - 1) / this.fps).toFixed(1),
                        bad: !this.valid && this.mismatchAt >= 0 && this.step >= this.mismatchAt,
                    };
                },

                render() {
                    if (!view) return;
                    const f = frames[this.step];
                    const s = this.stepData(this.step);
                    const balls = f[this.frame] || [];
                    let aim = null, trails = null;
                    if (s && s.kind === 'shot' && s.shot && this.frame === 0) {
                        const cue = (f[0] && f[0][0]) || (s.placeCue ? [s.placeCue.x, s.placeCue.y] : null);
                        if (cue) aim = { x: cue[0], y: cue[1], angle: s.shot.angle, power: s.shot.power };
                    }
                    if (this.trails && this.frame > 0) {
                        trails = [];
                        for (let n = 0; n < 16; n++) {
                            const pts = [];
                            for (let k = 0; k <= this.frame; k++) { const b = f[k] && f[k][n]; if (b) pts.push(b); }
                            const moved = pts.length > 1 && (pts[0][0] !== pts[pts.length - 1][0] || pts[0][1] !== pts[pts.length - 1][1] || pts.length < this.frame + 1);
                            trails.push(moved ? pts : null);
                        }
                    }
                    view.draw({ balls, aim, trails, place: s && s.placeCue && this.frame === 0 ? s.placeCue : null });
                },

                chip(n) { return chipStyle(n); },
                timeLabel() {
                    const t = this.frame / this.fps;
                    return t.toFixed(1) + ' s';
                },
            };
        });

        /** Live table: polls the panel proxy every ~1 s, draws the balls, shows the room state. */
        window.Alpine.data('kiyLive', (cfg) => {
            let view = null, timer = 0, stopped = false;
            return {
                status: 'loading', error: null, room: null, updated: null, orientation: readOrientation(),

                async init() {
                    await this.poll();
                },

                destroy() {
                    stopped = true;
                    clearTimeout(timer);
                    if (view) view.destroy();
                },

                async poll() {
                    if (stopped) return;
                    try {
                        const r = await fetchJson(cfg.url);
                        this.room = r;
                        this.status = r.finished ? 'finished' : 'ok';
                        this.error = null;
                        this.updated = new Date().toLocaleTimeString();
                        await this.$nextTick();
                        setGame(r.game);
                        if (!view && this.$refs.canvas) view = new TableView(this.$refs.canvas, r.table, this.orientation);
                        if (view) {
                            view.draw({
                                balls: r.balls || [],
                                place: null,
                                dim: !!r.finished,
                            });
                        }
                    } catch (e) {
                        if (e.status === 404) { this.status = 'gone'; this.error = null; if (view) view.draw(Object.assign({}, view.last || {}, { dim: true })); return; }
                        this.status = this.room ? 'stale' : 'error';
                        this.error = e.message;
                    }
                    if (!stopped) timer = setTimeout(() => this.poll(), cfg.interval || 1000);
                },

                rotate() {
                    this.orientation = this.orientation === 'landscape' ? 'portrait' : 'landscape';
                    saveOrientation(this.orientation);
                    if (view) view.setOrientation(this.orientation);
                },

                seatName(i) {
                    const s = this.room && this.room.seats && this.room.seats[i];
                    if (!s) return '—';
                    return s.name || (s.bot ? 'Bot' : 'Oyunçu ' + (i + 1));
                },
                group(i) { return groupLabel(this.room && this.room.groups ? this.room.groups[i] : 'None'); },
                onTable() {
                    const b = (this.room && this.room.balls) || [];
                    const out = [];
                    for (let n = 1; n < 16; n++) if (b[n]) out.push(n);
                    return out;
                },
                potted() {
                    const b = (this.room && this.room.balls) || [];
                    const out = [];
                    for (let n = 1; n < 16; n++) if (!b[n]) out.push(n);
                    return out;
                },
                chip(n) { return chipStyle(n); },
            };
        });
    };
    if (window.Alpine) registerComponents(); else document.addEventListener('alpine:init', registerComponents);
})();
