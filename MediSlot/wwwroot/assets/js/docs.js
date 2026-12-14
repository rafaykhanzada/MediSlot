/* ==========================================================================
   MediSlot · docs.js
   Documentation pages: live search on the home page, Ctrl K, guide filter,
   "On this page" highlighting, copy buttons, code tabs, print and feedback.
   Everything here is an enhancement: without JavaScript the search box
   submits ?q= to the server, and the feedback form posts normally.
   ========================================================================== */
(function () {
    'use strict';

    function $(sel, root) { return (root || document).querySelector(sel); }
    function $$(sel, root) { return Array.prototype.slice.call((root || document).querySelectorAll(sel)); }
    function words(q) { return (q || '').toLowerCase().split(/\s+/).filter(Boolean); }
    function matches(hay, ws) { hay = hay.toLowerCase(); return ws.every(function (w) { return hay.indexOf(w) !== -1; }); }

    /* ---------------- Home: live search (same rule as DocsCatalog.Search) ---------------- */
    var form = $('[data-docs-search]');
    var input = form && $('input[type="search"]', form);
    if (form && input) {
        var index = [];
        try { index = JSON.parse($('[data-docs-index]', form).textContent || '[]'); } catch (e) { index = []; }
        var region = $('[data-docs-results]');
        var line = $('[data-docs-resultline]');
        var list = $('[data-docs-resultlist]');
        var none = $('[data-docs-none]');
        var clear = $('[data-docs-clear]');
        var tpl = $('[data-docs-result-template]');

        var render = function () {
            var q = input.value;
            var ws = words(q);
            var hits = ws.length ? index.filter(function (a) { return matches(a.t + ' ' + a.k + ' ' + a.sec, ws); }) : [];
            region.hidden = ws.length === 0;
            clear.hidden = ws.length === 0;
            none.hidden = !(ws.length && hits.length === 0);
            line.textContent = ws.length ? hits.length + (hits.length === 1 ? ' guide' : ' guides') + ' for “' + q.trim() + '”' : '';
            list.textContent = '';
            hits.forEach(function (h) {
                var row = tpl.content.firstElementChild.cloneNode(true);
                row.setAttribute('href', h.href);
                $('[data-t]', row).textContent = h.t;
                $('[data-m]', row).textContent = h.sec + ' · ' + h.m + ' min read';
                list.appendChild(row);
            });
            var url = new URL(window.location.href);
            if (ws.length) { url.searchParams.set('q', q.trim()); } else { url.searchParams.delete('q'); }
            history.replaceState(null, '', url.pathname + url.search + url.hash);
        };

        input.addEventListener('input', render);
        form.addEventListener('submit', function (e) {
            e.preventDefault();
            render();
            var first = $('a', list);
            if (first) { first.focus(); }
        });
        clear.addEventListener('click', function (e) { e.preventDefault(); input.value = ''; render(); input.focus(); });
        $$('[data-docs-chip]').forEach(function (chip) {
            chip.addEventListener('click', function (e) {
                e.preventDefault();
                input.value = chip.getAttribute('data-docs-chip');
                render();
                input.focus();
            });
        });
        input.addEventListener('keydown', function (e) {
            if (e.key === 'Escape' && input.value) { e.preventDefault(); input.value = ''; render(); }
        });
    }

    /* ---------------- Ctrl K / ⌘K: focus search on the home page, otherwise go there ---------------- */
    function openSearch() {
        if (input) {
            input.focus();
            input.select();
            input.scrollIntoView({ block: 'center' });
        } else {
            window.location.href = '/docs#search';
        }
    }
    document.addEventListener('keydown', function (e) {
        if ((e.ctrlKey || e.metaKey) && !e.altKey && (e.key === 'k' || e.key === 'K')) {
            e.preventDefault();
            openSearch();
        }
    });
    $$('[data-docs-search-link]').forEach(function (a) {
        if (input) { a.addEventListener('click', function (e) { e.preventDefault(); openSearch(); }); }
    });
    if (input && window.location.hash === '#search' && !input.value) { input.focus(); }

    /* ---------------- Guide sidebar filter ---------------- */
    var filter = $('[data-docs-filter]');
    if (filter) {
        var nav = filter.closest('nav');
        var noneMsg = $('[data-docs-filter-none]', nav);
        filter.addEventListener('input', function () {
            var ws = words(filter.value);
            var shown = 0;
            $$('.msd-side__group', nav).forEach(function (group) {
                var visible = 0;
                $$('.msd-side__link', group).forEach(function (link) {
                    var hay = link.getAttribute('data-docs-filter-item') || link.textContent;
                    var ok = !ws.length || matches(hay + ' ' + link.textContent, ws);
                    link.hidden = !ok;
                    if (ok) { visible++; }
                });
                group.hidden = visible === 0;
                shown += visible;
            });
            noneMsg.hidden = shown > 0;
        });
    }

    /* ---------------- "On this page": highlight the section being read ---------------- */
    var toc = $('[data-docs-toc]');
    if (toc && 'IntersectionObserver' in window) {
        var links = $$('a[href^="#"]', toc);
        var heads = links.map(function (a) { return document.getElementById(a.getAttribute('href').slice(1)); }).filter(Boolean);
        var setCurrent = function (id) {
            links.forEach(function (a) {
                if (a.getAttribute('href') === '#' + id) { a.setAttribute('aria-current', 'location'); }
                else { a.removeAttribute('aria-current'); }
            });
        };
        var update = function () {
            var current = heads[0];
            heads.forEach(function (h) { if (h.getBoundingClientRect().top < 140) { current = h; } });
            if (current) { setCurrent(current.id); }
        };
        var io = new IntersectionObserver(update, { rootMargin: '0px 0px -60% 0px' });
        heads.forEach(function (h) { io.observe(h); });
        window.addEventListener('scroll', update, { passive: true });
        links.forEach(function (a) { a.addEventListener('click', function () { setCurrent(a.getAttribute('href').slice(1)); }); });
        update();
    }

    /* ---------------- Copy buttons ---------------- */
    function copyText(text) {
        if (navigator.clipboard && window.isSecureContext) { return navigator.clipboard.writeText(text); }
        return new Promise(function (resolve, reject) {
            var ta = document.createElement('textarea');
            ta.value = text;
            ta.setAttribute('readonly', '');
            ta.className = 'msd-skip';
            document.body.appendChild(ta);
            ta.select();
            try { document.execCommand('copy') ? resolve() : reject(); } catch (e) { reject(e); }
            document.body.removeChild(ta);
        });
    }
    function flash(btn, done) {
        var label = $('[data-docs-copy-label]', btn);
        if (!label) { return; }
        var original = label.getAttribute('data-original') || label.textContent;
        label.setAttribute('data-original', original);
        label.textContent = done;
        clearTimeout(btn._docsTimer);
        btn._docsTimer = setTimeout(function () { label.textContent = original; }, 2000);
    }
    $$('[data-docs-copy-link]').forEach(function (btn) {
        btn.addEventListener('click', function () {
            copyText(window.location.origin + window.location.pathname).then(function () { flash(btn, 'Link copied'); }, function () { flash(btn, 'Copy failed'); });
        });
    });
    $$('[data-docs-copy]').forEach(function (btn) {
        btn.addEventListener('click', function () {
            var key = btn.getAttribute('data-docs-copy');
            // In a tabbed code card, copy the example that is showing.
            var card = btn.closest('[data-docs-tabs]');
            var source = card ? $('[role="tabpanel"]:not([hidden])', card) : $('[data-docs-copy-source="' + key + '"]');
            if (!source) { return; }
            copyText(source.textContent).then(function () { flash(btn, 'Copied'); }, function () { flash(btn, 'Copy failed'); });
        });
    });

    /* ---------------- Tabs (code examples, responses) ---------------- */
    $$('[data-docs-tabs]').forEach(function (card) {
        var tabs = $$('[role="tab"]', card);
        var select = function (tab, focus) {
            tabs.forEach(function (t) {
                var on = t === tab;
                t.setAttribute('aria-selected', on ? 'true' : 'false');
                t.tabIndex = on ? 0 : -1;
                var panel = document.getElementById(t.getAttribute('aria-controls'));
                if (panel) { panel.hidden = !on; }
            });
            if (focus) { tab.focus(); }
        };
        tabs.forEach(function (tab, i) {
            tab.addEventListener('click', function () { select(tab, false); });
            tab.addEventListener('keydown', function (e) {
                var next = null;
                if (e.key === 'ArrowRight') { next = tabs[(i + 1) % tabs.length]; }
                else if (e.key === 'ArrowLeft') { next = tabs[(i - 1 + tabs.length) % tabs.length]; }
                else if (e.key === 'Home') { next = tabs[0]; }
                else if (e.key === 'End') { next = tabs[tabs.length - 1]; }
                if (next) { e.preventDefault(); select(next, true); }
            });
        });
        $$('[role="tabpanel"]', card).forEach(function (p) { p.tabIndex = 0; });
    });

    /* ---------------- Print ---------------- */
    $$('[data-docs-print]').forEach(function (btn) { btn.addEventListener('click', function () { window.print(); }); });

    /* ---------------- "Was this page helpful?" ---------------- */
    var fb = $('[data-docs-feedback]');
    if (fb && window.fetch && window.FormData) {
        var helpful = null;
        $$('button[name="helpful"]', fb).forEach(function (b) { b.addEventListener('click', function () { helpful = b.value; }); });
        fb.addEventListener('submit', function (e) {
            e.preventDefault();
            var data = new FormData(fb);
            data.set('helpful', helpful || 'true');
            var thanks = $('[data-docs-thanks]');
            // The clicked answer shows it's working; a second click waits for this post
            if (fb.__sending) { return; }
            fb.__sending = true;
            var clicked = $('button[name="helpful"][value="' + (helpful || 'true') + '"]', fb);
            if (window.MediSlot && MediSlot.busyButton) { MediSlot.busyButton(clicked, true); }
            fetch(fb.action, { method: 'POST', body: data, headers: { 'X-Requested-With': 'XMLHttpRequest' }, credentials: 'same-origin' })
                .then(function (res) {
                    if (!res.ok) { throw new Error('HTTP ' + res.status); }
                    fb.hidden = true;
                    thanks.textContent = helpful === 'false' ? '✓ Thanks — we’ll improve this page.' : '✓ Thanks — glad it helped.';
                    thanks.hidden = false;
                })
                .catch(function () {
                    // Fall back to a normal post; form.submit() leaves out the clicked button's value.
                    var h = document.createElement('input');
                    h.type = 'hidden';
                    h.name = 'helpful';
                    h.value = helpful || 'true';
                    $$('button[name="helpful"]', fb).forEach(function (b) { b.name = ''; });
                    fb.appendChild(h);
                    fb.submit();
                });
        });
    }
})();
