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

    /* ---------------- Toasts (Design system › Toasts) ---------------- */
    var TOAST_ICONS = { success: 'check', info: 'mark-info', warning: 'mark-alert', danger: 'mark-alert' };
    var TOAST_MS = 6000;
    var TOAST_MAX = 3;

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

    function removeToast(el) {
        if (el && el.parentNode) { el.parentNode.removeChild(el); }
    }

    // Newest on top, at most three: older ones beyond that are dropped.
    function trimToasts(container) {
        var all = container.querySelectorAll('[data-ms-toast]');
        for (var i = TOAST_MAX; i < all.length; i++) { removeToast(all[i]); }
    }

    // Success, info and warning close after 6 s; the time pauses while the pointer or focus is on the toast.
    // Errors (no data-ms-timed) stay until dismissed.
    function armToast(el) {
        if (el.__msArmed || !el.hasAttribute('data-ms-timed')) { return; }
        el.__msArmed = true;
        var left = TOAST_MS, started = 0, timer = null;
        function run() { started = Date.now(); timer = setTimeout(function () { removeToast(el); }, left); }
        function hold() {
            if (!timer) { return; }
            clearTimeout(timer); timer = null;
            left = Math.max(800, left - (Date.now() - started));
        }
        function release() {
            if (timer || el.matches(':hover') || el.contains(document.activeElement)) { return; }
            run();
        }
        el.addEventListener('mouseenter', hold);
        el.addEventListener('mouseleave', release);
        el.addEventListener('focusin', hold);
        el.addEventListener('focusout', function () { setTimeout(release, 0); });
        run();
    }

    /**
     * Show a toast in the page's .ms-toasts stack (same markup as _Alerts).
     * @param {'success'|'danger'|'warning'|'info'} kind
     * @param {string} title  what happened
     * @param {string} [text] what it means for the patient or the slot
     * @param {Object|Element} [opts] { meta, actions: [{ label, href, primary, drawer }], container }
     *                                 (an Element is taken as the container, as before)
     */
    function toast(kind, title, text, opts) {
        if (opts && opts.nodeType === 1) { opts = { container: opts }; }
        opts = opts || {};
        var container = opts.container || document.querySelector('[data-ms-toasts]') || document.querySelector('.ms-toasts');
        if (!container) {
            container = document.createElement('div');
            container.className = 'ms-toasts';
            container.setAttribute('data-ms-toasts', '');
            document.body.appendChild(container);
        }
        var timed = kind !== 'danger';
        var el = document.createElement('div');
        el.className = 'ms-toast ms-toast--' + kind;
        el.setAttribute('role', timed ? 'status' : 'alert');
        el.setAttribute('aria-atomic', 'true');
        el.setAttribute('data-ms-toast', '');
        if (timed) { el.setAttribute('data-ms-timed', 'true'); }

        var main = document.createElement('div');
        main.className = 'ms-toast__main';

        var ic = document.createElement('span');
        ic.className = 'ms-toast__icon';
        ic.appendChild(icon(TOAST_ICONS[kind] || 'mark-info', 16, 2.4));

        var body = document.createElement('div');
        body.className = 'ms-toast__body';
        var head = document.createElement('div');
        head.className = 'ms-toast__head';
        var strong = document.createElement('strong');
        strong.className = 'ms-toast__title';
        strong.textContent = title;
        var when = document.createElement('span');
        when.className = 'ms-toast__time';
        when.textContent = 'Just now';
        head.appendChild(strong);
        head.appendChild(when);
        body.appendChild(head);
        if (text) {
            var span = document.createElement('span');
            span.className = 'ms-toast__text';
            span.textContent = text;
            body.appendChild(span);
        }
        if (opts.meta) {
            var meta = document.createElement('span');
            meta.className = 'ms-toast__meta ms-num';
            meta.textContent = opts.meta;
            body.appendChild(meta);
        }
        if (opts.actions && opts.actions.length) {
            var row = document.createElement('div');
            row.className = 'ms-toast__actions';
            opts.actions.slice(0, 2).forEach(function (a) {
                var link = document.createElement('a');
                link.className = 'ms-toast__btn' + (a.primary ? ' ms-toast__btn--primary' : '');
                link.href = a.href || '#';
                link.textContent = a.label;
                if (a.drawer) { link.setAttribute('data-ms-drawer-open', a.drawer); }
                row.appendChild(link);
            });
            body.appendChild(row);
        }

        var close = document.createElement('button');
        close.type = 'button';
        close.className = 'ms-toast__close';
        close.setAttribute('aria-label', 'Dismiss notification');
        close.setAttribute('data-ms-dismiss', '');
        close.appendChild(icon('x', 16, 2));

        main.appendChild(ic);
        main.appendChild(body);
        main.appendChild(close);
        el.appendChild(main);
        if (timed) {
            var bar = document.createElement('div');
            bar.className = 'ms-toast__bar';
            bar.setAttribute('aria-hidden', 'true');
            var fill = document.createElement('span');
            fill.className = 'ms-toast__fill';
            bar.appendChild(fill);
            el.appendChild(bar);
        }

        container.insertBefore(el, container.firstChild);
        trimToasts(container);
        armToast(el);
        return el;
    }

    // Toasts the server rendered with the page.
    document.querySelectorAll('[data-ms-toasts]').forEach(function (c) {
        trimToasts(c);
        c.querySelectorAll('[data-ms-toast]').forEach(armToast);
    });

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
        if (dismiss) { removeToast(dismiss.closest('.ms-toast')); return; }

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
