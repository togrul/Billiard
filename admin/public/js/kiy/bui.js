/*
 * Kiy Admin — Beautiful UI motion for Filament (plain JS + Alpine, no React).
 *
 * Ported from Beautiful UI — https://www.beautifului.dev
 * MIT License, Copyright (c) 2026 Shane Levine.
 * Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
 * documentation files (the "Software"), to deal in the Software without restriction, including without limitation
 * the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to
 * permit persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright
 * notice and this permission notice shall be included in all copies or substantial portions of the Software.
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND.
 *
 * What is here (styles: public/css/kiy-bui.css):
 * - glide():        GlideMenu — one highlight layer that glides between rows (sidebar groups, wizard steps).
 * - confirmations:  the Recommendation Card "Accepted" state — after a confirmation modal is submitted and closes, a
 *                   frozen copy of the card stays for a beat with its button turned into the confirmed state, then fades.
 * - wizard:         Approval Card steps — rolling "2 / 4" counter with chevrons, step content slides in, height animates.
 * - buiInsights:    Alpine component for the Insight Cards widget; SVG line chart in the Liveline look with scrubbing.
 * Everything re-applies itself after Livewire morphs and SPA navigation, and respects prefers-reduced-motion.
 */
(() => {
    if (window.__kiyBui) return;
    window.__kiyBui = true;

    const reduced = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const svgNS = 'http://www.w3.org/2000/svg';
    let pointer = { x: -1, y: -1 };
    document.addEventListener('pointermove', (e) => { pointer = { x: e.clientX, y: e.clientY }; }, { passive: true, capture: true });

    /* ------------------------------------------------------------------ GlideMenu */
    // A single hover layer that glides between interactive rows (220ms strong ease-out; opacity 150ms).
    function glide(container, rowSelector, { axis = 'y', onState } = {}) {
        if (!container || container.__buiGlide) return;
        container.__buiGlide = true;
        container.classList.add('bui-glide');
        if (getComputedStyle(container).position === 'static') container.style.position = 'relative';
        const hl = document.createElement('span');
        hl.className = 'bui-glide-highlight';
        hl.setAttribute('aria-hidden', 'true');
        container.prepend(hl);
        let placed = false;

        const moveTo = (target, instant) => {
            if (!(target instanceof Element)) return;
            const row = target.closest(rowSelector);
            if (!row || !container.contains(row)) return;
            const c = container.getBoundingClientRect();
            const r = row.getBoundingClientRect();
            if (instant || !placed) hl.classList.add('is-instant');
            if (axis === 'y') {
                hl.style.top = (r.top - c.top) + 'px';
                hl.style.height = r.height + 'px';
                hl.style.left = (r.left - c.left) + 'px';
                hl.style.width = r.width + 'px';
                hl.style.right = 'auto';
            } else {
                hl.style.left = (r.left - c.left + container.scrollLeft) + 'px';
                hl.style.width = r.width + 'px';
                hl.style.top = (r.top - c.top) + 'px';
                hl.style.height = r.height + 'px';
                hl.style.right = 'auto';
                hl.style.transition = 'left 220ms cubic-bezier(0.23,1,0.32,1), width 220ms cubic-bezier(0.23,1,0.32,1), opacity 150ms ease';
            }
            if (hl.classList.contains('is-instant')) { void hl.offsetWidth; requestAnimationFrame(() => hl.classList.remove('is-instant')); }
            placed = true;
            hl.style.opacity = '1';
            container.classList.add('is-gliding');
            if (onState) onState(true);
        };
        const hide = () => {
            hl.style.opacity = '0';
            container.classList.remove('is-gliding');
            if (onState) onState(false);
        };
        container.addEventListener('mouseover', (e) => moveTo(e.target));
        container.addEventListener('mouseleave', hide);
        container.addEventListener('focusin', (e) => { if (e.target.matches(':focus-visible')) moveTo(e.target); });
        container.addEventListener('focusout', (e) => { if (!container.contains(e.relatedTarget)) hide(); });
        container.__buiGlideMoveTo = moveTo;

        // after an SPA swap the pointer may already sit on a row: show the layer there at once
        if (pointer.x >= 0) {
            const under = document.elementFromPoint(pointer.x, pointer.y);
            if (under && container.contains(under) && under.closest(rowSelector)) moveTo(under, true);
        }
    }

    function setupSidebar() {
        document.querySelectorAll('.fi-sidebar .fi-sidebar-group').forEach((g) => glide(g, '.fi-sidebar-item-btn'));
    }

    /* ------------------------------------------------------------------ Rolling digits (odometer) */
    function setDigits(el, value, animate) {
        const prev = el.__buiValue;
        el.__buiValue = value;
        if (prev === undefined || prev === value || !animate || reduced()) { el.textContent = value; return; }
        const from = parseInt(prev, 10), to = parseInt(value, 10);
        const down = Number.isFinite(from) && Number.isFinite(to) && to < from;
        el.textContent = '';
        for (let i = 0; i < value.length; i++) {
            const o = prev[i] ?? '', n = value[i] ?? '';
            if (o === n) { el.appendChild(document.createTextNode(n)); continue; }
            const box = document.createElement('span');
            box.className = 'bui-roll';
            const track = document.createElement('span');
            const top = document.createElement('span'), bottom = document.createElement('span');
            top.textContent = down ? n : o;
            bottom.textContent = down ? o : n;
            track.append(top, bottom);
            track.style.transform = `translateY(${down ? '-1em' : '0'})`;
            box.appendChild(track);
            el.appendChild(box);
            requestAnimationFrame(() => requestAnimationFrame(() => { track.style.transform = `translateY(${down ? '0' : '-1em'})`; }));
        }
        clearTimeout(el.__buiRollT);
        el.__buiRollT = setTimeout(() => { if (el.__buiValue === value) el.textContent = value; }, 400);
    }

    /* ------------------------------------------------------------------ Wizard → Approval Card steps */
    const chevron = (d) => `<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${d}"/></svg>`;

    function setupWizard(root) {
        root.classList.add('bui-wizard');
        const header = root.querySelector(':scope > .fi-sc-wizard-header');
        if (header) glide(header, '.fi-sc-wizard-header-step-btn', { axis: 'x' });
        const footer = root.querySelector(':scope > .fi-sc-wizard-footer');
        if (!footer) return;
        let nav = footer.querySelector(':scope > .bui-steps-nav');
        if (!nav) {
            nav = document.createElement('div');
            nav.className = 'bui-steps-nav';
            nav.innerHTML = `<button type="button" data-dir="-1" aria-label="Əvvəlki addım">${chevron('M18 15l-6-6-6 6')}</button>`
                + '<span class="bui-steps-count" aria-live="polite"></span>'
                + `<button type="button" data-dir="1" aria-label="Növbəti addım">${chevron('M6 9l6 6 6-6')}</button>`;
            nav.addEventListener('click', (e) => {
                const b = e.target.closest('button[data-dir]');
                if (!b || b.disabled) return;
                const wrap = b.dataset.dir === '-1'
                    ? footer.querySelector('[x-on\\:click="goToPreviousStep"]')
                    : footer.querySelector('[x-on\\:click*="requestNextStep"]');
                const btn = wrap && (wrap.querySelector('button, a') || wrap);
                if (btn) btn.click();
            });
            footer.prepend(nav);
            nav.querySelector('.bui-steps-count').__buiValue = undefined;
        }
        syncWizard(root);
    }

    function syncWizard(root) {
        const steps = [...root.querySelectorAll(':scope > .fi-sc-wizard-header .fi-sc-wizard-header-step')];
        const panes = [...root.querySelectorAll(':scope > .fi-sc-wizard-step')];
        const total = steps.length || panes.length;
        let index = steps.findIndex((s) => s.classList.contains('fi-active'));
        if (index < 0) index = panes.findIndex((s) => s.classList.contains('fi-active'));
        if (index < 0 || !total) return;
        const nav = root.querySelector(':scope > .fi-sc-wizard-footer > .bui-steps-nav');
        if (nav) {
            setDigits(nav.querySelector('.bui-steps-count'), `${index + 1} / ${total}`, root.__buiIndex !== undefined);
            nav.querySelector('[data-dir="-1"]').disabled = index <= 0;
            nav.querySelector('[data-dir="1"]').disabled = index >= total - 1;
        }
        const prev = root.__buiIndex;
        root.__buiIndex = index;
        const h = root.offsetHeight;
        if (prev !== undefined && prev !== index && !reduced()) {
            const pane = panes[index];
            if (pane) {
                pane.classList.remove('bui-step-in', 'bui-step-back');
                void pane.offsetWidth;
                pane.classList.add('bui-step-in');
                if (index < prev) pane.classList.add('bui-step-back');
                setTimeout(() => pane.classList.remove('bui-step-in', 'bui-step-back'), 420);
            }
            const from = root.__buiHeight;
            if (from && Math.abs(from - h) > 1) {
                root.style.height = from + 'px';
                void root.offsetHeight;
                root.classList.add('bui-resizing');
                root.style.height = h + 'px';
                clearTimeout(root.__buiResizeT);
                root.__buiResizeT = setTimeout(() => { root.classList.remove('bui-resizing'); root.style.height = ''; root.__buiHeight = root.offsetHeight; }, 380);
            }
        }
        if (!root.classList.contains('bui-resizing')) root.__buiHeight = h;
    }

    /* ------------------------------------------------------------------ Confirmations: the "confirmed" state */
    let pending = null;
    // how long the confirmed card holds before fading (ms); adjustable for screenshots: KiyBui.confirmHoldMs = 4000
    const api = window.KiyBui = { confirmHoldMs: 560 };

    function stripLive(node) {
        // the frozen copy must not boot Alpine / Livewire or keep ids
        const all = [node, ...node.querySelectorAll('*')];
        for (const el of all) {
            for (const a of [...el.attributes]) {
                if (/^(x-|wire:|@|:|id$|autofocus$|tabindex$|name$|for$|aria-(labelledby|describedby|controls)$)/.test(a.name)) el.removeAttribute(a.name);
            }
        }
        node.setAttribute('inert', '');
        node.setAttribute('aria-hidden', 'true');
        return node;
    }

    // A copy of the card without Alpine/Livewire attributes, hidden parts kept hidden: stripping x-show/x-cloak would
    // otherwise reveal hidden field hints, errors and helpers, the copy would grow and its footer would be cut off.
    function snapshot(win) {
        const copy = win.cloneNode(true);
        const src = win.querySelectorAll('*');
        const dst = copy.querySelectorAll('*');
        for (let i = 0; i < src.length && i < dst.length; i++) {
            if (src[i].getClientRects().length === 0 && getComputedStyle(src[i]).display === 'none') dst[i].style.display = 'none';
        }
        return copy;
    }

    function remember(win) {
        if (!win || reduced()) return;
        const modal = win.closest('.fi-modal');
        const livewire = win.closest('[wire\\:id]');
        pending = { win, modal, livewireId: livewire ? livewire.getAttribute('wire:id') : null, at: Date.now(), rect: win.getBoundingClientRect(), copy: snapshot(win) };
    }

    document.addEventListener('submit', (e) => {
        if (e.target instanceof Element && e.target.matches('.fi-modal-window.bui-confirm')) remember(e.target);
    }, true);
    document.addEventListener('click', (e) => {
        const btn = e.target instanceof Element ? e.target.closest('.bui-confirm .fi-modal-footer-actions .fi-btn') : null;
        if (!btn) return;
        const win = btn.closest('.bui-confirm');
        if (btn.matches('[type="submit"], [wire\\:click*="callMountedAction"]')) remember(win);
        else pending = null; // cancel
    }, true);
    document.addEventListener('keydown', (e) => { if (e.key === 'Escape') pending = null; }, true);

    function showConfirmed() {
        const p = pending;
        pending = null;
        if (!p || Date.now() - p.at > 20000 || reduced()) return;
        const live = p.win.isConnected && p.win.offsetParent !== null ? p.win : null;
        const rect = live ? live.getBoundingClientRect() : p.rect;
        if (!rect.width) return;
        const card = stripLive(live ? snapshot(live) : p.copy.cloneNode(true));
        card.classList.remove('fi-transition-enter', 'fi-transition-enter-start', 'fi-transition-enter-end', 'fi-transition-leave', 'fi-transition-leave-start', 'fi-transition-leave-end');
        card.classList.add('bui-ghost-card');
        // same place and width; the height follows the content (never clip the footer), kept on screen
        Object.assign(card.style, { left: rect.left + 'px', top: Math.max(8, rect.top) + 'px', width: rect.width + 'px', height: 'auto', minHeight: rect.height + 'px', maxHeight: 'calc(100vh - 16px)', display: '' });
        const buttons = [...card.querySelectorAll('.fi-modal-footer-actions .fi-btn')];
        const submit = buttons.reverse().find((b) => !b.classList.contains('fi-color-gray')) || buttons[0];
        if (submit) {
            submit.classList.add('bui-accepted-btn');
            submit.innerHTML = '<span class="bui-check"><svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 6L9 17l-5-5"/></svg></span><span>Təsdiqləndi</span>';
        }
        const layer = document.createElement('div');
        layer.className = 'bui-ghost-layer';
        layer.setAttribute('aria-hidden', 'true');
        const overlay = document.createElement('div');
        overlay.className = 'bui-ghost-overlay';
        layer.append(overlay, card);
        document.documentElement.appendChild(layer);
        if (live) live.style.visibility = 'hidden';
        const hold = api.confirmHoldMs;
        setTimeout(() => layer.classList.add('is-leaving'), hold);
        setTimeout(() => { layer.remove(); if (live) live.style.visibility = ''; }, hold + 340);
    }

    // Filament closes the action modal stack with 'sync-action-modals' (newActionNestingIndex: null) after a successful call
    window.addEventListener('sync-action-modals', (e) => {
        if (!pending) return;
        const d = e.detail || {};
        if (pending.livewireId && d.id && d.id !== pending.livewireId) return;
        if (d.newActionNestingIndex === null || d.newActionNestingIndex === undefined) showConfirmed();
        else pending = null; // the action opened a nested modal instead
    }, true);

    /* ------------------------------------------------------------------ Insight Cards chart (Liveline look) */
    function smooth(values, perSegment = 9) {
        const n = values.length;
        if (n < 3) return values.slice();
        const out = [];
        for (let i = 0; i < n - 1; i++) {
            const p0 = values[Math.max(0, i - 1)], p1 = values[i], p2 = values[i + 1], p3 = values[Math.min(n - 1, i + 2)];
            for (let s = 0; s < perSegment; s++) {
                const t = s / perSegment, t2 = t * t, t3 = t2 * t;
                out.push(0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3));
            }
        }
        out.push(values[n - 1]);
        // the spline may overshoot between points; never below the lowest real value (counts and money don't go negative)
        const floor = Math.min(...values);
        return out.map((v) => Math.max(v, floor));
    }

    const fmt = {
        int: (v) => Math.round(v).toString().replace(/\B(?=(\d{3})+(?!\d))/g, ' '),
        usd: (v) => '$' + (Math.round(v * 100) / 100).toFixed(2).replace(/\B(?=(\d{3})+(?!\d))/g, ' '),
    };
    const ease = (t) => 1 - Math.pow(1 - t, 3);

    function el(name, attrs = {}) {
        const n = document.createElementNS(svgNS, name);
        for (const k in attrs) n.setAttribute(k, attrs[k]);
        return n;
    }

    /**
     * opts: { labels: [...], series: [{name, color, values}], format: 'int'|'usd', fill: bool, grid: bool, onHover(dayIndex|null) }
     */
    function BuiChart(stage, opts) {
        const pad = { top: opts.grid ? 34 : 40, right: 8, bottom: 22, left: 0 };
        let series = opts.series.map((s) => ({ ...s, dense: smooth(s.values.map(Number)) }));
        let shown = series.map((s) => s.dense.slice());
        let raf = 0, hoverDay = null;
        const uid = 'bui' + Math.random().toString(36).slice(2, 8);

        const svg = el('svg', { 'aria-hidden': 'true', focusable: 'false' });
        stage.appendChild(svg);
        const cursor = document.createElement('span');
        cursor.className = 'bui-chart-cursor';
        cursor.hidden = true;
        const anchor = document.createElement('span');
        anchor.className = 'bui-chart-tip-anchor';
        anchor.hidden = true;
        stage.append(cursor, anchor);
        if (!series.length || !series[0].values.length) {
            const empty = document.createElement('div');
            empty.className = 'bui-chart-empty';
            empty.textContent = 'Məlumat yoxdur';
            stage.appendChild(empty);
            return { update() {}, destroy() {} };
        }

        function scale() {
            const all = series.flatMap((s, i) => shown[i]);
            let min = Math.min(...all, ...series.flatMap((s) => s.values)), max = Math.max(...all, ...series.flatMap((s) => s.values));
            if (min === max) { min -= 1; max += 1; }
            const span = max - min;
            if (min >= 0 && min - span * 0.12 < 0) min = 0; else min -= span * 0.12;
            max += span * 0.08;
            const w = stage.clientWidth, h = stage.clientHeight;
            return { w, h, x: (i, n) => pad.left + (n <= 1 ? 0 : i / (n - 1)) * (w - pad.left - pad.right), y: (v) => pad.top + (1 - (v - min) / (max - min)) * (h - pad.top - pad.bottom), min, max };
        }

        function render(drawIn) {
            const sc = scale();
            svg.setAttribute('viewBox', `0 0 ${sc.w} ${sc.h}`);
            svg.textContent = '';
            const defs = el('defs');
            svg.appendChild(defs);
            if (opts.grid) {
                const g = el('g', { class: 'bui-grid' });
                for (let k = 0; k < 3; k++) {
                    const v = sc.min + (sc.max - sc.min) * (k + 0.5) / 3;
                    const y = sc.y(v);
                    g.appendChild(el('line', { x1: 0, x2: sc.w, y1: y, y2: y, 'stroke-dasharray': '2 4' }));
                    const t = el('text', { x: 6, y: y - 4, class: 'bui-axis' });
                    t.textContent = fmt[opts.format](v);
                    g.appendChild(t);
                }
                svg.appendChild(g);
            }
            const labelsLen = opts.labels.length;
            if (labelsLen > 1) {
                const g = el('g');
                [0, Math.floor((labelsLen - 1) / 2), labelsLen - 1].forEach((d, k) => {
                    const t = el('text', { x: sc.x(d, labelsLen), y: sc.h - 6, class: 'bui-axis', 'text-anchor': k === 0 ? 'start' : (k === 2 ? 'end' : 'middle') });
                    t.textContent = opts.labels[d];
                    g.appendChild(t);
                });
                svg.appendChild(g);
            }
            series.forEach((s, i) => {
                const pts = shown[i].map((v, j) => [sc.x(j, shown[i].length), sc.y(v)]);
                const d = pts.map((p, j) => (j ? 'L' : 'M') + p[0].toFixed(2) + ' ' + p[1].toFixed(2)).join(' ');
                if (opts.fill) {
                    const gid = `${uid}-g${i}`;
                    const grad = el('linearGradient', { id: gid, x1: 0, y1: 0, x2: 0, y2: 1 });
                    grad.append(el('stop', { offset: '0%', 'stop-color': s.color, 'stop-opacity': i === 0 ? 0.14 : 0.08 }), el('stop', { offset: '100%', 'stop-color': s.color, 'stop-opacity': 0 }));
                    defs.appendChild(grad);
                    const area = el('path', { d: `${d} L ${pts[pts.length - 1][0].toFixed(2)} ${sc.h - pad.bottom} L ${pts[0][0].toFixed(2)} ${sc.h - pad.bottom} Z`, fill: `url(#${gid})` });
                    if (drawIn) area.style.cssText = 'opacity:0;transition:opacity 700ms ease 200ms';
                    svg.appendChild(area);
                    if (drawIn) requestAnimationFrame(() => requestAnimationFrame(() => { area.style.opacity = '1'; }));
                }
                const line = el('path', { d, fill: 'none', stroke: s.color, 'stroke-width': 2.25, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' });
                svg.appendChild(line);
                const end = pts[pts.length - 1];
                const dot = el('circle', { cx: end[0], cy: end[1], r: 3, fill: s.color });
                svg.appendChild(dot);
                if (drawIn) {
                    const len = line.getTotalLength();
                    line.style.strokeDasharray = `${len}`;
                    line.style.strokeDashoffset = `${len}`;
                    dot.style.opacity = '0';
                    line.getBoundingClientRect();
                    line.style.transition = 'stroke-dashoffset 900ms cubic-bezier(0.16, 1, 0.3, 1)';
                    dot.style.transition = 'opacity 200ms ease 650ms';
                    requestAnimationFrame(() => { line.style.strokeDashoffset = '0'; dot.style.opacity = '1'; });
                }
            });
            if (hoverDay !== null) placeCursor(lastProgress);
        }

        let lastProgress = 0;
        function placeCursor(progress) {
            lastProgress = progress;
            const n = series[0].dense.length;
            const di = Math.round(progress * (n - 1));
            const day = Math.round(progress * (series[0].values.length - 1));
            const sc = scale();
            const x = sc.x(di, n);
            const pct = (x / sc.w) * 100;
            cursor.hidden = false;
            cursor.style.left = pct + '%';
            anchor.hidden = false;
            anchor.style.left = Math.min(Math.max(pct, 28), 72) + '%';
            if (day !== hoverDay || !anchor.firstChild) {
                hoverDay = day;
                const tip = document.createElement('div');
                tip.className = 'bui-chart-tip';
                tip.innerHTML = `<span class="bui-chart-tip-day">${opts.labels[day] ?? ''}</span>` + series.map((s) =>
                    `<span class="bui-chart-tip-item"><i style="background:${s.color}"></i>${fmt[opts.format](s.values[day] ?? 0)}</span>`).join('');
                anchor.replaceChildren(tip);
                if (opts.onHover) opts.onHover(day);
            }
        }
        function hideCursor() {
            cursor.hidden = true;
            anchor.hidden = true;
            anchor.textContent = '';
            if (hoverDay !== null && opts.onHover) opts.onHover(null);
            hoverDay = null;
        }
        const progressOf = (e) => {
            const r = stage.getBoundingClientRect();
            const sc = scale();
            const x = e.clientX - r.left;
            return Math.max(0, Math.min(1, (x - pad.left) / Math.max(1, sc.w - pad.left - pad.right)));
        };
        stage.addEventListener('pointerdown', (e) => placeCursor(progressOf(e)));
        stage.addEventListener('pointermove', (e) => placeCursor(progressOf(e)));
        stage.addEventListener('pointerleave', hideCursor);
        stage.addEventListener('pointercancel', hideCursor);
        stage.addEventListener('pointerup', (e) => { if (e.pointerType !== 'mouse') hideCursor(); });
        stage.addEventListener('blur', hideCursor);
        stage.addEventListener('keydown', (e) => {
            const days = series[0].values.length;
            if (!['ArrowLeft', 'ArrowRight', 'Home', 'End', 'Escape'].includes(e.key)) return;
            e.preventDefault();
            e.stopPropagation();
            if (e.key === 'Escape') { hideCursor(); return; }
            let day = hoverDay === null ? days - 1 : hoverDay;
            if (e.key === 'ArrowLeft') day = Math.max(0, day - 1);
            if (e.key === 'ArrowRight') day = Math.min(days - 1, day + 1);
            if (e.key === 'Home') day = 0;
            if (e.key === 'End') day = days - 1;
            hoverDay = null;
            placeCursor(days > 1 ? day / (days - 1) : 0);
        });

        const ro = new ResizeObserver(() => render(false));
        ro.observe(stage);
        render(!reduced());

        return {
            // morph the line to new values (Liveline lerps instead of jumping)
            update(next) {
                const target = next.map((s) => ({ ...s, dense: smooth(s.values.map(Number)) }));
                const from = shown.map((d) => d.slice());
                series = target;
                cancelAnimationFrame(raf);
                if (reduced() || from[0].length !== target[0].dense.length) { shown = target.map((s) => s.dense.slice()); render(false); return; }
                const t0 = performance.now();
                const step = (now) => {
                    const t = Math.min(1, (now - t0) / 420), k = ease(t);
                    shown = target.map((s, i) => s.dense.map((v, j) => from[i][j] + (v - from[i][j]) * k));
                    render(false);
                    if (t < 1) raf = requestAnimationFrame(step);
                };
                raf = requestAnimationFrame(step);
                if (hoverDay !== null) { hoverDay = null; placeCursor(lastProgress); }
            },
            destroy() { ro.disconnect(); cancelAnimationFrame(raf); },
        };
    }
    window.BuiChart = BuiChart;

    function insightsComponent(pages) {
        return {
            pages,
            page: 0,
            leaving: false,
            metric: {},
            hover: {},
            charts: {},
            init() {
                this.$nextTick(() => this.draw(0));
            },
            destroy() {
                Object.values(this.charts).forEach((c) => c.destroy());
            },
            seriesOf(i) {
                const p = this.pages[i];
                if (p.kind === 'compare') return p.series.map((s) => ({ name: s.name, color: s.color, values: s.values }));
                const m = p.metrics[this.metric[i] ?? 0];
                return [{ name: m.label, color: p.color, values: m.values }];
            },
            formatOf(i) {
                const p = this.pages[i];
                return p.kind === 'compare' ? p.format : p.metrics[this.metric[i] ?? 0].format;
            },
            draw(i) {
                const p = this.pages[i];
                if (!p || p.kind === 'allocation' || this.charts[i]) return;
                const stage = this.$root.querySelector(`[data-bui-chart="${i}"]`);
                if (!stage) return;
                const self = this;
                this.charts[i] = BuiChart(stage, {
                    labels: p.labels,
                    series: this.seriesOf(i),
                    get format() { return self.formatOf(i); },
                    fill: p.kind === 'compare',
                    grid: p.kind === 'anomaly',
                    onHover: (day) => { self.hover = { ...self.hover, [i]: day }; },
                });
            },
            go(i) {
                if (i === this.page) return;
                const swap = () => { this.page = i; this.leaving = false; this.$nextTick(() => this.draw(i)); };
                if (reduced()) { swap(); return; }
                this.leaving = true;
                setTimeout(swap, 120);
            },
            move(d) {
                this.go((this.page + d + this.pages.length) % this.pages.length);
            },
            setMetric(i, m) {
                this.metric = { ...this.metric, [i]: m };
                if (this.charts[i]) this.charts[i].update(this.seriesOf(i));
            },
            threshold(i) {
                const p = this.pages[i];
                return p.metrics ? p.metrics[this.metric[i] ?? 0].threshold : '';
            },
            hoverLabel(i) {
                const day = this.hover[i];
                if (day === null || day === undefined) return '';
                const p = this.pages[i];
                const label = p.labels[day] ?? '';
                if (p.kind === 'compare') return label + ' · ' + p.series.map((s) => s.name + ' ' + fmt[p.format](s.values[day] ?? 0)).join(' · ');
                const m = p.metrics[this.metric[i] ?? 0];
                return label + ' · ' + fmt[m.format](m.values[day] ?? 0);
            },
        };
    }

    document.addEventListener('alpine:init', () => window.Alpine.data('buiInsights', insightsComponent));
    if (window.Alpine && typeof window.Alpine.data === 'function') window.Alpine.data('buiInsights', insightsComponent);

    /* ------------------------------------------------------------------ apply + re-apply after morphs and SPA swaps */
    function setupAll() {
        setupSidebar();
        document.querySelectorAll('.fi-sc-wizard').forEach((w) => {
            if (!w.classList.contains('bui-wizard') || !w.querySelector(':scope > .fi-sc-wizard-footer > .bui-steps-nav')) setupWizard(w);
            else syncWizard(w);
        });
    }
    let queued = false;
    const queue = () => {
        if (queued) return;
        queued = true;
        requestAnimationFrame(() => { queued = false; setupAll(); });
    };
    function start() {
        setupAll();
        // on <html>, so the observer survives Livewire swapping <body> on SPA navigation
        new MutationObserver(queue).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['class'] });
    }
    document.addEventListener('livewire:navigated', setupAll);
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start);
    else start();
})();
