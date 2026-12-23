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
    var TOAST_ICONS = { success: 'circle-check', info: 'info', warning: 'alert', danger: 'alert-circle' };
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
        ic.appendChild(icon(TOAST_ICONS[kind] || 'info', 24, 2));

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

    /* ---------------- Loading (components.css › Loading) ----------------
       Shared pieces for every wait in the app; no page draws its own spinner.
       HIG progress-indicators.md › Best practices, loading.md › Showing progress,
       buttons.md › Mobile (activity indicator in the button), voiceover.md › Navigation. */
    function msToken(name, fallback) {
        var v = parseFloat(getComputedStyle(root).getPropertyValue(name));
        return isNaN(v) ? fallback : v;
    }
    var BUSY_DELAY = msToken('--ms-busy-delay', 300);   // show nothing for fast responses
    var BUSY_MIN = msToken('--ms-busy-min', 400);       // once shown, no flicker
    var REQUEST_TIMEOUT = 15000;

    function spinner(size) {
        var s = document.createElement('span');
        s.className = 'ms-spinner' + (size === 'sm' ? ' ms-spinner--sm' : '');
        s.setAttribute('aria-hidden', 'true');
        return s;
    }

    // One polite live region per layout ([data-ms-announcer]); created here if a page lacks it.
    function announcer() {
        var el = document.querySelector('[data-ms-announcer]');
        if (!el) {
            el = document.createElement('div');
            el.className = 'ms-sr-only';
            el.setAttribute('role', 'status');
            el.setAttribute('aria-live', 'polite');
            el.setAttribute('aria-atomic', 'true');
            el.setAttribute('data-ms-announcer', '');
            document.body.appendChild(el);
        }
        return el;
    }
    var announceTimer = null;
    function announce(text) {
        var el = announcer();
        clearTimeout(announceTimer);
        el.textContent = '';
        // Cleared first, so the same message twice in a row is still read
        announceTimer = setTimeout(function () { el.textContent = text; }, 60);
    }

    /**
     * Mark a region busy while `work` (a promise) runs. aria-busy goes on at once; the visible
     * state (default: dimmed via .ms-is-loading) only after BUSY_DELAY, and then stays at least
     * BUSY_MIN. Resolves or rejects with the work's own result once the indicator is gone.
     * @param {Element} el
     * @param {Promise} work
     * @param {Object} [opts] { delay, min, onShow, onHide }
     */
    function busy(el, work, opts) {
        opts = opts || {};
        var delay = opts.delay != null ? opts.delay : BUSY_DELAY;
        var min = opts.min != null ? opts.min : BUSY_MIN;
        // Counted per region, so overlapping requests (a newer search) share one indicator
        el.__msBusyCount = (el.__msBusyCount || 0) + 1;
        el.setAttribute('aria-busy', 'true');
        var timer = setTimeout(function () {
            if (!el.__msShownAt) { el.__msShownAt = Date.now(); }
            if (opts.onShow) { opts.onShow(); } else { el.classList.add('ms-is-loading'); }
        }, delay);
        function finish(skipHold) {
            clearTimeout(timer);
            el.__msBusyCount = Math.max(0, el.__msBusyCount - 1);
            var last = el.__msBusyCount === 0;
            var shownAt = el.__msShownAt;
            var wait = last && shownAt && !skipHold ? Math.max(0, min - (Date.now() - shownAt)) : 0;
            return new Promise(function (resolve) { setTimeout(resolve, wait); }).then(function () {
                if (!last || el.__msBusyCount > 0) { return; }   // a newer request is still running
                el.removeAttribute('aria-busy');
                el.classList.remove('ms-is-loading');
                if (el.__msShownAt && opts.onHide) { opts.onHide(); }
                el.__msShownAt = 0;
            });
        }
        return Promise.resolve(work).then(
            function (v) { return finish(false).then(function () { return v; }); },
            function (err) { return finish(err && err.kind === 'aborted').then(function () { throw err; }); });
    }

    /**
     * fetch() with a 15 s timeout and a plain reason when it fails: err.kind is
     * 'aborted' (caller cancelled), 'timeout', 'offline', 'network' or 'server' (non-2xx).
     * opts.signal (an AbortSignal) cancels it, as with fetch.
     */
    function request(url, opts) {
        opts = Object.assign({ credentials: 'same-origin' }, opts || {});
        var outer = opts.signal;
        var ctl = new AbortController();
        var timedOut = false;
        var timer = setTimeout(function () { timedOut = true; ctl.abort(); }, opts.timeout || REQUEST_TIMEOUT);
        if (outer) {
            if (outer.aborted) { ctl.abort(); }
            else { outer.addEventListener('abort', function () { ctl.abort(); }, { once: true }); }
        }
        var init = Object.assign({}, opts, { signal: ctl.signal });
        delete init.timeout;
        function fail(kind, status) {
            var e = new Error('Request failed: ' + kind);
            e.kind = kind;
            e.status = status;
            return e;
        }
        return fetch(url, init).then(function (r) {
            clearTimeout(timer);
            if (!r.ok) { throw fail('server', r.status); }
            return r;
        }, function () {
            clearTimeout(timer);
            throw fail(outer && outer.aborted ? 'aborted' : timedOut ? 'timeout' : navigator.onLine === false ? 'offline' : 'network');
        });
    }

    // What to tell people when a request fails, and what they can do (writing.md › Best practices)
    var FAILURE_TEXT = {
        offline: 'You’re offline. Check the connection, then try again.',
        timeout: 'This is taking longer than usual. Try again.',
        network: 'Couldn’t reach MediSlot. Check the connection, then try again.',
        server: 'Something went wrong on the server. Try again, or reload the page.'
    };
    function failureText(err) { return FAILURE_TEXT[err && err.kind] || FAILURE_TEXT.network; }

    /**
     * Show an error with a retry where an indicator was. role="alert" makes the screen reader read it
     * once, so callers don't also announce() it.
     * @param {Element} parent  where the message goes (first child)
     * @param {Object} o { text, retry: function, retryLabel, link: { label, href } }
     */
    function inlineError(parent, o) {
        var old = parent.querySelector(':scope > .ms-inline-error');
        if (old) { old.remove(); }
        var el = document.createElement('div');
        el.className = 'ms-inline-error';
        el.setAttribute('role', 'alert');
        el.setAttribute('data-ms-inline-error', '');
        el.appendChild(icon('alert', 18, 2));
        var body = document.createElement('div');
        body.className = 'ms-inline-error__body';
        var text = document.createElement('span');
        text.textContent = o.text;
        body.appendChild(text);
        var row = document.createElement('div');
        row.className = 'ms-inline-error__actions';
        if (o.retry) {
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'ms-btn ms-btn--secondary ms-btn--sm';
            btn.textContent = o.retryLabel || 'Try again';
            btn.addEventListener('click', function () { el.remove(); o.retry(); });
            row.appendChild(btn);
        }
        if (o.link) {
            var a = document.createElement('a');
            a.className = 'ms-inline-error__link';
            a.href = o.link.href;
            a.textContent = o.link.label;
            row.appendChild(a);
        }
        if (row.children.length) { body.appendChild(row); }
        el.appendChild(body);
        parent.insertBefore(el, parent.firstChild);
        return el;
    }

    /* Busy buttons. A button with data-ms-busy-label="Saving…" holds both labels in one grid cell
       from the start, so the longer one sets the width and nothing moves when it switches. */
    function prepareBusyLabel(btn) {
        if (btn.__msStack || !btn.hasAttribute('data-ms-busy-label')) { return; }
        var stack = document.createElement('span');
        stack.className = 'ms-btn__stack';
        var idle = document.createElement('span');
        idle.className = 'ms-btn__idle';
        while (btn.firstChild) { idle.appendChild(btn.firstChild); }
        var busyPart = document.createElement('span');
        busyPart.className = 'ms-btn__busy';
        busyPart.appendChild(spinner('sm'));
        busyPart.appendChild(document.createTextNode(btn.getAttribute('data-ms-busy-label')));
        stack.appendChild(idle);
        stack.appendChild(busyPart);
        btn.appendChild(stack);
        btn.__msStack = idle;
    }
    document.querySelectorAll('[data-ms-busy-label]').forEach(prepareBusyLabel);

    // Change a button's text without losing its busy label (availability "Save 3 changes", reschedule "Move to 4:30 PM").
    function setButtonText(btn, text) {
        if (btn.__msStack) { btn.__msStack.textContent = text; } else { btn.textContent = text; }
    }

    function buttonLabel(btn) {
        return ((btn.__msStack || btn).textContent || '').replace(/\s+/g, ' ').trim();
    }

    /**
     * Put a button into (on = true) or out of its busy state. The click is taken at once
     * (.is-pending, aria-disabled; `disabled` is never set, so the submitter's name/value still post);
     * the spinner and the screen-reader announcement follow after BUSY_DELAY.
     */
    function busyButton(btn, on) {
        if (!btn) { return; }
        clearTimeout(btn.__msBusyTimer);
        if (!on) {
            btn.classList.remove('is-pending', 'is-busy');
            if (btn.__msWasDisabled !== true) { btn.removeAttribute('aria-disabled'); }
            var sp = btn.querySelector(':scope > .ms-btn__spinner');
            if (sp) { sp.remove(); }
            btn.style.removeProperty('--ms-btn-fg');
            return;
        }
        btn.__msWasDisabled = btn.getAttribute('aria-disabled') === 'true';
        btn.classList.add('is-pending');
        btn.setAttribute('aria-disabled', 'true');
        btn.__msBusyTimer = setTimeout(function () {
            if (!btn.classList.contains('is-pending')) { return; }
            prepareBusyLabel(btn);
            if (!btn.hasAttribute('data-ms-busy-label') && !btn.querySelector(':scope > .ms-btn__spinner')) {
                btn.style.setProperty('--ms-btn-fg', getComputedStyle(btn).color);
                var sp2 = spinner('sm');
                sp2.classList.add('ms-btn__spinner');
                btn.appendChild(sp2);
            }
            btn.classList.add('is-busy');
            announce(btn.getAttribute('data-ms-busy-label') || buttonLabel(btn) + ', in progress');
        }, BUSY_DELAY);
    }

    function submitButtons(form) {
        return Array.prototype.filter.call(form.elements, function (el) {
            return el.matches('button:not([type]), button[type="submit"], input[type="submit"]');
        });
    }

    function releaseForm(form) {
        form.__msSubmitting = false;
        submitButtons(form).forEach(function (b) { busyButton(b, false); });
    }

    // Unobtrusive validation runs in its own submit handler first; skip forms it found invalid.
    function failsValidation(form) {
        var $ = window.jQuery;
        var v = $ && $.fn && $.fn.validate && $(form).data('validator');
        return !!(v && typeof v.numberOfInvalids === 'function' && v.numberOfInvalids() > 0);
    }

    /* Every POST form submits once (opt out with data-ms-resubmit on the form). A flag blocks a second
       submit — another button, Enter, the booking shortcut — and the clicked button shows it's working. */
    document.addEventListener('submit', function (e) {
        var form = e.target;
        if ((form.getAttribute('method') || 'get').toLowerCase() !== 'post' || form.hasAttribute('data-ms-resubmit')) { return; }
        if (form.__msSubmitting) { e.preventDefault(); return; }
        if (e.defaultPrevented || failsValidation(form)) { return; }
        form.__msSubmitting = true;
        var buttons = submitButtons(form);
        var submitter = e.submitter && buttons.indexOf(e.submitter) !== -1 ? e.submitter : buttons[0];
        buttons.forEach(function (b) { if (b !== submitter) { b.setAttribute('aria-disabled', 'true'); } });
        if (submitter && submitter.classList.contains('ms-btn')) { busyButton(submitter, true); }
        else if (submitter) { submitter.setAttribute('aria-disabled', 'true'); }
    });

    // Back/forward cache brings the page back as it was left: undo any busy state.
    window.addEventListener('pageshow', function (e) {
        if (!e.persisted) { return; }
        document.querySelectorAll('form').forEach(function (f) { if (f.__msSubmitting) { releaseForm(f); } });
        document.querySelectorAll('.is-pending, .is-busy').forEach(function (b) { busyButton(b, false); });
        document.querySelectorAll('.ms-is-loading').forEach(function (el) { el.classList.remove('ms-is-loading'); el.removeAttribute('aria-busy'); });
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

    /* ---------------- PWA: service worker + "Install app" buttons ([data-ms-install], hidden until installable) ----
       Service workers only run in a secure context (HTTPS, or localhost); on plain HTTP this does nothing. */
    if ('serviceWorker' in navigator && window.isSecureContext) {
        window.addEventListener('load', function () {
            navigator.serviceWorker.register('/sw.js').catch(function () { /* the app works without it */ });
        });
    }

    var installPrompt = null;
    function showInstall(visible) {
        document.querySelectorAll('[data-ms-install]').forEach(function (btn) { btn.hidden = !visible; });
    }
    window.addEventListener('beforeinstallprompt', function (e) {
        e.preventDefault();          // keep the browser's mini-bar away; offer our own button instead
        installPrompt = e;
        showInstall(true);
    });
    window.addEventListener('appinstalled', function () {
        installPrompt = null;
        showInstall(false);
        toast('success', 'App installed', 'Open AIMS from your home screen or apps list.');
    });
    document.addEventListener('click', function (e) {
        var btn = e.target.closest('[data-ms-install]');
        if (!btn || !installPrompt) { return; }
        installPrompt.prompt();
        installPrompt.userChoice.finally(function () { installPrompt = null; showInstall(false); });
    });

    window.MediSlot = window.MediSlot || {};
    window.MediSlot.toast = toast;
    window.MediSlot.openModal = openModal;
    window.MediSlot.closeModal = function (id) { closeModal(document.getElementById(id)); };
    window.MediSlot.setTheme = setTheme;
    window.MediSlot.spinner = spinner;
    window.MediSlot.announce = announce;
    window.MediSlot.busy = busy;
    window.MediSlot.request = request;
    window.MediSlot.failureText = failureText;
    window.MediSlot.inlineError = inlineError;
    window.MediSlot.busyButton = busyButton;
    window.MediSlot.setButtonText = setButtonText;
    window.MediSlot.releaseForm = releaseForm;
})();
