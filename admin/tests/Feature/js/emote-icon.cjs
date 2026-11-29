// Runs public/js/kiy/kiy-art.js with a recording 2D context and prints what the emote icon (60x60) drew, as JSON.
const fs = require('fs');
const ops = new Map();
function ctx(c) {
    const list = []; ops.set(c, list);
    const state = {};
    return new Proxy(state, {
        get(t, k) {
            if (k in t) return t[k];
            if (k === 'measureText') return () => ({ width: 10 });
            if (k === 'createLinearGradient' || k === 'createRadialGradient' || k === 'createPattern') return () => ({ addColorStop() {} });
            if (k === 'getImageData') return (x, y, w, h) => ({ data: new Uint8ClampedArray(w * h * 4) });
            return (...a) => list.push([k, ...a.map(v => (v !== null && typeof v === 'object') ? '#obj' : v)]);
        },
        set(t, k, v) { t[k] = v; if (k === 'fillStyle') list.push(['fillStyle', v]); return true; },
    });
}
global.window = {};
global.document = {
    createElement: () => {
        const c = { width: 0, height: 0, toDataURL: () => 'data:' };
        c.getContext = () => c._g || (c._g = ctx(c));
        return c;
    },
};
eval(fs.readFileSync(process.argv[2], 'utf8'));
const made = window.KiyArt.make('emote', 'emote_test', {}, { bubble: '#2A1E3C', text: '#F5EDDE', iconBg: 'rgba(227, 188, 106, 0.18)', icon: '#F0CE83' }, { symbol: '🎱', phrase: 'Salam' });
process.stdout.write(JSON.stringify({ w: made.art.width, h: made.art.height, ops: ops.get(made.art) || [] }));
