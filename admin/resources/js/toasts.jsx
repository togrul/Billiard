// Kiy Admin toasts: every Filament notification is shown with Sonner (https://sonner.emilkowal.ski).
//
// How it is wired:
// - resources/views/vendor/filament-notifications/notifications.blade.php renders each notification the Filament
//   Notifications component holds as an invisible <div data-kiy-toast="{json}"> instead of Filament's own card.
//   That covers Notification::make()->send() in an action, session-flashed notifications after a redirect or an
//   SPA navigation, and notifications sent from the browser (new FilamentNotification().send()).
// - This island watches the page for those nodes, calls Sonner's toast once per notification id, then tells the
//   server the notification is closed (the same 'notificationsClosed' event Filament's own cards send).
// - <Toaster /> lives in a div appended to <html>, outside <body>: Livewire's SPA navigation swaps the body,
//   the toaster and the toasts on screen survive the swap.
import React from 'react';
import { createRoot } from 'react-dom/client';
import { Toaster, toast } from 'sonner';

const SELECTOR = '[data-kiy-toast]';
const seen = new Set();
let pendingClosed = [];
let closeTimer = 0;

function closeOnServer(id) {
    // batched like Filament's notification.js: one 'notificationsClosed' for the toasts that arrived together
    pendingClosed.push(id);
    clearTimeout(closeTimer);
    closeTimer = setTimeout(() => {
        const ids = [...new Set(pendingClosed.splice(0))];
        if (ids.length) window.dispatchEvent(new CustomEvent('notificationsClosed', { detail: { ids } }));
    }, 50);
}

function Body({ html }) {
    // the body was sanitised on the server (Filament's own sanitiser, the same one its notification card uses)
    return <span dangerouslySetInnerHTML={{ __html: html }} />;
}

function navigate(url, newTab) {
    if (newTab) {
        window.open(url, '_blank', 'noopener');
        return;
    }
    if (window.Livewire && typeof window.Livewire.navigate === 'function') window.Livewire.navigate(url);
    else window.location.href = url;
}

/** The first simple action (a link, or an event dispatch) becomes Sonner's action button; the next one its cancel button. */
function actionsOf(list) {
    const simple = (Array.isArray(list) ? list : [])
        .filter((a) => a && a.label && (a.url || a.event || a.shouldClose))
        .slice(0, 2)
        .map((a) => ({
            label: a.label,
            onClick: () => {
                if (a.event) {
                    const detail = Array.isArray(a.eventData) ? a.eventData : (a.eventData || {});
                    if (window.Livewire && typeof window.Livewire.dispatch === 'function') window.Livewire.dispatch(a.event, detail);
                    else window.dispatchEvent(new CustomEvent(a.event, { detail }));
                }
                if (a.url) navigate(a.url, Boolean(a.shouldOpenUrlInNewTab));
            },
        }));
    return { action: simple[0], cancel: simple[1] };
}

export function showToast(n) {
    if (!n || !n.id || seen.has(n.id)) return;
    seen.add(n.id);

    const kind = { success: 'success', danger: 'error', warning: 'warning', info: 'info' }[n.status] || 'message';
    const title = n.title || n.bodyText || '';
    const { action, cancel } = actionsOf(n.actions);
    const options = {
        id: n.id,
        description: n.title && n.body ? <Body html={n.body} /> : undefined,
        duration: n.duration === 'persistent' ? Infinity : (Number(n.duration) > 0 ? Number(n.duration) : 6000),
        action,
        cancel,
        // danger toasts are announced at once to screen readers (Sonner reads the others politely)
        important: n.status === 'danger',
    };
    if (kind === 'message') toast(title, options);
    else toast[kind](title, options);

    closeOnServer(n.id);
}

function scan(root) {
    (root || document).querySelectorAll(SELECTOR).forEach((el) => {
        let data = null;
        try { data = JSON.parse(el.getAttribute('data-kiy-toast') || 'null'); } catch (e) { data = null; }
        if (data) showToast(data);
    });
}

function mount() {
    if (window.__kiyToaster) return;
    window.__kiyToaster = true;

    const host = document.createElement('div');
    host.id = 'kiy-toaster';
    document.documentElement.appendChild(host);
    createRoot(host).render(
        <Toaster
            position="top-right"
            closeButton
            visibleToasts={4}
            offset={16}
            gap={10}
            containerAriaLabel="Bildirişlər"
            toastOptions={{ closeButtonAriaLabel: 'Bağla', className: 'kiy-toast' }}
        />,
    );

    scan(document);
    new MutationObserver((records) => {
        for (const r of records) {
            for (const node of r.addedNodes) {
                if (node.nodeType !== 1) continue;
                if (node.matches(SELECTOR)) scan(node.parentNode);
                else if (node.querySelector(SELECTOR)) scan(node);
            }
            if (r.type === 'attributes' && r.target.matches && r.target.matches(SELECTOR)) scan(r.target.parentNode);
        }
    }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-kiy-toast'] });
    document.addEventListener('livewire:navigated', () => scan(document));

    window.KiyToast = { show: showToast, toast };
}

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', mount);
else mount();
