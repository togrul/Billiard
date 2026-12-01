/*
 * The item studio's live preview and save (app/Filament/Pages/ItemStudio.php). The form's state is turned into the
 * item's look and card style exactly as app/Support/StudioLooks.php does on the server, then KiyArt draws it.
 * Saving: the server checks the form and writes the item (saveItem), then every picture KiyArt makes goes up one by
 * one (putArt), then finish() uploads the user's own pictures and goes back to the catalog.
 */
(function () {
    'use strict';

    const RARITY = { common: 'ADİ', rare: 'NADİR', epic: 'EPİK', legendary: 'ƏFSANƏVİ', mythic: 'MİFİK' };
    const HOLES = { thin: 0.62, medium: 0.548, thick: 0.46 };

    function rgb(hex) {
        const m = /^#?([0-9a-f]{6})$/i.exec(hex || '');
        if (!m) return 'rgb(62, 230, 255)';
        const v = parseInt(m[1], 16);
        return `rgb(${v >> 16 & 255}, ${v >> 8 & 255}, ${v & 255})`;
    }

    /** The form's state → what KiyArt draws (StudioLooks::itemJson / styleJson in the browser). */
    function toArt(d) {
        d = d || {};
        const type = d.type, look = Object.assign({}, d.look || {}), style = {};
        if (Array.isArray(look.palette) === false && look.palette && typeof look.palette === 'object') look.palette = Object.values(look.palette);
        if (type === 'cue' || type === 'table') {
            // a table's glow may be two colours, "#3EE6FF,#FF4FD8" (StudioLooks::joinGlow)
            const first = (look.glow || '').trim(), second = type === 'table' ? (d.glow2 || '').trim() : '';
            look.glow = d.glowOn ? (first && second ? first + ',' + second : first) : '';
        }
        if (type === 'avatar_frame') {
            const r = [d.ring0 || '#FCE9B6', d.ring1 || '#94672A', d.ring2 || '#E3BC6A', d.ring3 || '#5E401A'];
            style.ring = `conic-gradient(from 210deg,${r.join(',')},${r[0]})`;
            style.hole = HOLES[d.ringWidth || 'medium'];
        }
        if (type === 'nameplate') {
            Object.assign(style, {
                color: d.npGradient ? 'rgba(0, 0, 0, 0)' : (d.npColor || '#F5EDDE'),
                font: d.npFont === 'serif' ? '"Playfair Display", Georgia, serif' : 'Inter',
                weight: String(d.npWeight || '700'), italic: !!d.npItalic,
                shadow: d.npGlow ? rgb(d.npGlowColor) + ' 0px 0px 12px' : 'none',
                gradient: !!d.npGradient, title: d.npTitle || '', titleColor: d.npTitleColor || '#9F988B',
            });
        }
        if (type === 'emote') {
            Object.assign(style, { bubble: d.emBubble || '#1C1C22', text: d.emText || '#F5EDDE', iconBg: rgb(d.emIconBg || '#E3BC6A').replace('rgb(', 'rgba(').replace(')', ', 0.18)'), icon: d.emIcon || '#F0CE83' });
        }
        return { type, look, style, opts: { sample: 'Toğrul', symbol: d.emSymbol || '🎱', phrase: d.name || 'Əla zərbə!' } };
    }

    window.kiyStudio = function ($wire) {
        return {
            busy: false, status: '', drawn: false, type: null, name: '', rarity: 'rare', rarityName: 'NADİR', priceHtml: '', _last: '',
            init() {
                this.tick();
                this._timer = setInterval(() => this.tick(), 300);
            },
            destroy() { clearInterval(this._timer); },
            tick() {
                if (!window.KiyArt) return;
                const d = $wire.$get('data') || {};
                const key = JSON.stringify(d);
                if (key === this._last) return;
                this._last = key;
                this.type = d.type || null;
                this.name = d.name || '';
                this.rarity = d.rarity || 'rare';
                this.rarityName = RARITY[this.rarity] || '';
                const p = parseInt(d.price || 0, 10);
                this.priceHtml = d.sale === 'shop_gold' ? `<i class="kiy-coin"></i>${p ? p.toLocaleString('az') : '—'}`
                    : d.sale === 'shop_chalk' ? `<i class="kiy-chalk"></i>${p ? p.toLocaleString('az') : '—'}`
                    : d.sale === 'earn' ? 'Qazanılır' : d.sale === 'bundle' ? 'Paketdə' : d.sale === 'free' ? 'Pulsuz' : '';
                const a = toArt(d);
                const box = this.$refs.art, extra = this.$refs.extra;
                box.querySelectorAll('canvas').forEach(c => c.remove());
                extra.innerHTML = '';
                this.drawn = false;
                if (!a.type) return;
                try {
                    const made = window.KiyArt.make(a.type, d.id || 'preview', a.look, a.style, a.opts);
                    if (!made) return;
                    const big = made.show || made.card;
                    big.className = 'kiy-shop-canvas';
                    box.appendChild(big);
                    this.drawn = true;
                    if (a.type === 'cue') { made.card.className = 'kiy-art-strip'; extra.appendChild(made.card); }
                    if (a.type === 'ball_set' || a.type === 'avatar_frame' || a.type === 'emote') {
                        const tmp = document.createElement('div');
                        window.KiyArt.preview(tmp, a.type, d.id || 'preview', a.look, a.style, a.opts);
                        [...tmp.children].slice(1).forEach(c => extra.appendChild(c));
                        if (a.type === 'emote') { made.art.className = 'kiy-art-icon'; extra.appendChild(made.art); }
                    }
                } catch (e) { console.error('kiy studio preview', e); }
            },
            async save() {
                if (this.busy) return;
                this.busy = true;
                this.status = 'Yoxlanılır…';
                try {
                    const id = await $wire.saveItem();
                    if (!id) { this.busy = false; return; }
                    const d = $wire.$get('data') || {};
                    const a = toArt(d);
                    this.status = 'Şəkillər çəkilir…';
                    await new Promise(r => setTimeout(r, 30));
                    const files = window.KiyArt.files(a.type, id, a.look, a.style, a.opts);
                    const paths = Object.keys(files);
                    let sent = 0;
                    for (let i = 0; i < paths.length; i++) {
                        this.status = `Şəkillər göndərilir: ${i + 1} / ${paths.length}`;
                        if (await $wire.putArt(id, paths[i], files[paths[i]])) sent++;
                    }
                    this.status = 'Tamamlanır…';
                    await $wire.finish(id, sent);
                } catch (e) {
                    console.error(e);
                    this.status = 'Xəta: ' + (e && e.message ? e.message : e);
                }
                this.busy = false;
            },
        };
    };

    window.KiyStudio = { toArt };
})();
