// Page transitions for the panel's SPA navigation (Filament ->spa(), Livewire wire:navigate).
// - A thin top loader that only appears when a page takes longer than a blink (prefetched pages swap silently).
// - The clicked sidebar item turns active at once, before the server answers.
// - The old page dims while waiting; the new page fades up when it arrives.
// - A "Yüklənir…" pill appears only for slow pages. Everything is skipped under prefers-reduced-motion.
(() => {
    if (window.__kiyNav) return;
    window.__kiyNav = true;

    const html = document.documentElement;
    const reduced = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const SHOW_AFTER = 90;      // ms before the bar shows (fast swaps stay invisible)
    const DIM_AFTER = 160;      // ms before the old page dims
    const PILL_AFTER = 700;     // ms before the "Yüklənir…" pill shows
    const GIVE_UP = 20000;      // safety: never leave the loader stuck

    let root, fill, pill, value = 0, trickle = 0, timers = [], active = false, shown = false;

    function ensure() {
        if (root && root.isConnected) return;
        // On <html>, outside <body>: Livewire swaps the body, the loader survives the swap and can finish.
        root = document.createElement('div');
        root.className = 'kiy-nav';
        root.setAttribute('aria-hidden', 'true');
        root.innerHTML = '<div class="kiy-nav__bar"><div class="kiy-nav__fill"></div></div>'
            + '<div class="kiy-nav__pill"><span class="kiy-nav__spin"></span>Yüklənir…</div>';
        fill = root.querySelector('.kiy-nav__fill');
        pill = root.querySelector('.kiy-nav__pill');
        html.appendChild(root);
    }

    function set(v) {
        value = Math.min(Math.max(v, 0), 1);
        fill.style.width = (value * 100).toFixed(2) + '%';
    }

    function clear() {
        timers.forEach(clearTimeout);
        timers = [];
        clearInterval(trickle);
        trickle = 0;
    }

    function samePath(a, b) {
        try { return new URL(a, location.href).pathname.replace(/\/$/, '') === new URL(b, location.href).pathname.replace(/\/$/, ''); }
        catch (e) { return false; }
    }

    // The clicked sidebar item becomes active immediately (the server's markup confirms it after the swap).
    function markSidebar(url) {
        const links = document.querySelectorAll('.fi-sidebar a[href]');
        let target = null;
        links.forEach((a) => { if (!target && samePath(a.href, url)) target = a; });
        if (!target) return;
        const item = target.closest('.fi-sidebar-item');
        if (!item) return;
        document.querySelectorAll('.fi-sidebar .fi-sidebar-item.fi-active').forEach((el) => el.classList.remove('fi-active'));
        item.classList.add('fi-active');
    }

    function start(url) {
        clear();
        ensure();
        active = true;
        shown = false;
        if (url) markSidebar(url);
        timers.push(setTimeout(() => {
            if (!active) return;
            shown = true;
            root.classList.add('is-on');
            set(0.12);
            trickle = setInterval(() => set(value + (0.92 - value) * (value < 0.5 ? 0.12 : 0.05)), 220);
        }, SHOW_AFTER));
        timers.push(setTimeout(() => { if (active) html.classList.add('kiy-nav-pending'); }, DIM_AFTER));
        timers.push(setTimeout(() => { if (active) pill.classList.add('is-on'); }, PILL_AFTER));
        timers.push(setTimeout(finish, GIVE_UP));
    }

    function finish() {
        const wasShown = shown;
        clear();
        active = false;
        shown = false;
        html.classList.remove('kiy-nav-pending');
        if (!root) return;
        pill.classList.remove('is-on');
        if (!wasShown) { root.classList.remove('is-on'); set(0); return; }
        set(1);
        timers.push(setTimeout(() => root.classList.remove('is-on'), 200));
        timers.push(setTimeout(() => { if (!active) set(0); }, 520));
    }

    function enter() {
        if (reduced()) return;
        html.classList.remove('kiy-nav-enter');
        void html.offsetWidth; // restart the animation
        html.classList.add('kiy-nav-enter');
        clearTimeout(enter.t);
        enter.t = setTimeout(() => html.classList.remove('kiy-nav-enter'), 700);
    }

    document.addEventListener('livewire:navigate', (e) => {
        const url = e.detail && e.detail.url ? String(e.detail.url) : null;
        // Reloading the page you're on: no dimming, just the bar.
        start(url && !samePath(url, location.href) ? url : null);
    });
    document.addEventListener('livewire:navigated', () => {
        const navigating = active;
        finish();
        if (navigating) enter();
    });
    // Normal full page loads (login, logout, links outside the panel) still get the bar.
    window.addEventListener('beforeunload', () => { if (!active) start(null); });
    window.addEventListener('pageshow', (e) => { if (e.persisted) finish(); });
})();
