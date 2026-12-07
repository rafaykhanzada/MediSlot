/* ==========================================================================
   MediSlot · theme.js
   Shared UI behaviour for the design's shell and components:
   theme attribute, sidebar collapse, user menu, toast dismiss,
   pressed-button groups, modals, disabled links, and a toast helper.
   No dependencies.
   ========================================================================== */
(function () {
    'use strict';

    var root = document.documentElement;
    var spriteUrl = (document.body && document.body.getAttribute('data-ms-icons')) || '';

    /* ---------------- Theme ([data-theme="dark"] tokens in theme.css) ---------------- */
    function setTheme(theme) {
        if (theme === 'dark') { root.setAttribute('data-theme', 'dark'); }
        else { root.removeAttribute('data-theme'); }
        try { localStorage.setItem('ms-theme', theme === 'dark' ? 'dark' : 'light'); } catch (e) { /* storage blocked */ }
    }
    try { if (localStorage.getItem('ms-theme') === 'dark') { root.setAttribute('data-theme', 'dark'); } } catch (e) { /* storage blocked */ }

    /* ---------------- Sidebar collapse (state kept in a cookie so the server renders it) ---------------- */
    function toggleSidebar(side) {
        var collapsed = !side.classList.contains('is-collapsed');
        side.classList.toggle('is-collapsed', collapsed);
        document.cookie = 'ms-sidebar=' + (collapsed ? 'collapsed' : 'expanded') + '; path=/; max-age=31536000; SameSite=Lax';
        var next = side.querySelector(collapsed ? '.ms-side__toggle--expand' : '.ms-side__toggle--collapse');
        if (next) { next.focus(); }
    }

    /* ---------------- Menus (user menu) ---------------- */
    function closeMenus(except) {
        document.querySelectorAll('[data-ms-menu-button][aria-expanded="true"]').forEach(function (btn) {
            if (btn === except) { return; }
            btn.setAttribute('aria-expanded', 'false');
            var menu = document.getElementById(btn.getAttribute('aria-controls'));
            if (menu) { menu.hidden = true; }
        });
    }

    function toggleMenu(btn) {
        var menu = document.getElementById(btn.getAttribute('aria-controls'));
        if (!menu) { return; }
        var open = btn.getAttribute('aria-expanded') !== 'true';
        closeMenus(btn);
        btn.setAttribute('aria-expanded', open ? 'true' : 'false');
        menu.hidden = !open;
        if (open) {
            var first = menu.querySelector('a, button');
            if (first) { first.focus(); }
        }
    }

    /* ---------------- Modals ---------------- */
    var lastTrigger = null;

    function openModal(id, trigger) {
        var backdrop = document.getElementById(id);
        if (!backdrop) { return; }
        lastTrigger = trigger || document.activeElement;
        backdrop.hidden = false;
        var focusable = backdrop.querySelector('[data-ms-autofocus], button, a[href], input, select, textarea');
        if (focusable) { focusable.focus(); }
    }

    function closeModal(backdrop) {
        if (!backdrop) { return; }
        backdrop.hidden = true;
        if (lastTrigger && lastTrigger.focus) { lastTrigger.focus(); }
        lastTrigger = null;
    }

    /* ---------------- Toasts ---------------- */
    var TOAST_ICONS = { success: 'circle-check', danger: 'alert', warning: 'alert', info: 'info' };

    function icon(name, size, stroke) {
        var ns = 'http://www.w3.org/2000/svg';
        var svg = document.createElementNS(ns, 'svg');
        svg.setAttribute('width', size);
        svg.setAttribute('height', size);
        svg.setAttribute('viewBox', '0 0 24 24');
        svg.setAttribute('fill', 'none');
        svg.setAttribute('stroke', 'currentColor');
        svg.setAttribute('stroke-width', stroke);
        svg.setAttribute('stroke-linecap', 'round');
        svg.setAttribute('stroke-linejoin', 'round');
        svg.setAttribute('aria-hidden', 'true');
        var use = document.createElementNS(ns, 'use');
        use.setAttribute('href', spriteUrl + '#i-' + name);
        svg.appendChild(use);
        return svg;
    }

    /**
     * Show a toast in a .ms-toasts container.
     * @param {'success'|'danger'|'warning'|'info'} kind
     * @param {string} title
     * @param {string} [text]
     * @param {Element} [container] defaults to the first .ms-toasts on the page
     */
    function toast(kind, title, text, container) {
        container = container || document.querySelector('.ms-toasts');
        if (!container) { return null; }
        var el = document.createElement('div');
        el.className = 'ms-toast ms-toast--' + kind;
        el.setAttribute('role', kind === 'danger' || kind === 'warning' ? 'alert' : 'status');

        var ic = document.createElement('span');
        ic.className = 'ms-toast__icon';
        ic.appendChild(icon(TOAST_ICONS[kind] || 'info', 20, 2));

        var body = document.createElement('div');
        body.className = 'ms-toast__body';
        var strong = document.createElement('strong');
        strong.className = 'ms-toast__title';
        strong.textContent = title;
        body.appendChild(strong);
        if (text) {
            var span = document.createElement('span');
            span.className = 'ms-toast__text';
            span.textContent = text;
            body.appendChild(span);
        }

        var close = document.createElement('button');
        close.type = 'button';
        close.className = 'ms-toast__close';
        close.setAttribute('aria-label', 'Dismiss');
        close.setAttribute('data-ms-dismiss', '');
        close.appendChild(icon('x', 16, 2));

        el.appendChild(ic);
        el.appendChild(body);
        el.appendChild(close);
        container.appendChild(el);
        return el;
    }

    /* ---------------- Event delegation ---------------- */
    document.addEventListener('click', function (e) {
        var t = e.target;

        // Elements marked aria-disabled never navigate or submit
        var disabled = t.closest('a[aria-disabled="true"], button[aria-disabled="true"]');
        if (disabled) { e.preventDefault(); return; }

        var sideBtn = t.closest('[data-ms-sidebar-toggle]');
        if (sideBtn) { var side = sideBtn.closest('.ms-side'); if (side) { toggleSidebar(side); } return; }

        var menuBtn = t.closest('[data-ms-menu-button]');
        if (menuBtn) { toggleMenu(menuBtn); return; }
        if (!t.closest('.ms-menu')) { closeMenus(null); }

        var dismiss = t.closest('[data-ms-dismiss]');
        if (dismiss) { var toastEl = dismiss.closest('.ms-toast'); if (toastEl) { toastEl.remove(); } return; }

        var pressed = t.closest('[data-ms-pressed-group] > button');
        if (pressed) {
            pressed.parentElement.querySelectorAll(':scope > button').forEach(function (b) {
                b.setAttribute('aria-pressed', b === pressed ? 'true' : 'false');
            });
            return;
        }

        var opener = t.closest('[data-ms-modal-open]');
        if (opener) { e.preventDefault(); openModal(opener.getAttribute('data-ms-modal-open'), opener); return; }

        var closer = t.closest('[data-ms-modal-close]');
        if (closer) { closeModal(closer.closest('.ms-modal-backdrop')); return; }

        if (t.classList && t.classList.contains('ms-modal-backdrop')) { closeModal(t); }
    });

    // Search is visual-only until a search feature exists (design: onSubmit = noop)
    document.addEventListener('submit', function (e) {
        if (e.target.matches('[data-ms-search]')) { e.preventDefault(); }
    });

    document.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape') { return; }
        var openBackdrop = document.querySelector('.ms-modal-backdrop:not([hidden])');
        if (openBackdrop) { closeModal(openBackdrop); return; }
        var openMenu = document.querySelector('[data-ms-menu-button][aria-expanded="true"]');
        if (openMenu) { closeMenus(null); openMenu.focus(); }
    });

    window.MediSlot = window.MediSlot || {};
    window.MediSlot.toast = toast;
    window.MediSlot.openModal = openModal;
    window.MediSlot.closeModal = function (id) { closeModal(document.getElementById(id)); };
    window.MediSlot.setTheme = setTheme;
})();
