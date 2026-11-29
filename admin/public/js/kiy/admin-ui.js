// Hides the filter trigger's count badge while no filter is active (Filament renders it as "0").
(() => {
    const sync = () => {
        document.querySelectorAll('.fi-ta-filters-dropdown .fi-icon-btn-badge-ctn, .fi-ta-filters-trigger-action .fi-icon-btn-badge-ctn').forEach((el) => {
            const hide = el.textContent.trim() === '0';
            if (el.hidden !== hide) el.hidden = hide;
        });
    };
    let queued = false;
    new MutationObserver(() => {
        if (queued) return;
        queued = true;
        requestAnimationFrame(() => { queued = false; sync(); });
    }).observe(document.documentElement, { childList: true, subtree: true, characterData: true });
    document.addEventListener('DOMContentLoaded', sync);
})();
