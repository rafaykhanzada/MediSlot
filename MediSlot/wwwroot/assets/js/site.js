/* ==========================================================================
   MediSlot · site.js
   Page-specific scripts. Each block runs only when its markup is present.
   ========================================================================== */
(function () {
    'use strict';

    var MS = window.MediSlot = window.MediSlot || {};

    /* ---------------- Shared formatters (same rules as Core/Utils/Fmt.cs) ---------------- */
    function digits(v) { return String(v || '').replace(/\D/g, ''); }

    function fmtCnic(v) {
        var d = digits(v).slice(0, 13);
        if (d.length <= 5) { return d; }
        if (d.length <= 12) { return d.slice(0, 5) + '-' + d.slice(5); }
        return d.slice(0, 5) + '-' + d.slice(5, 12) + '-' + d.slice(12);
    }

    function fmtPhone(v) {
        var d = digits(v);
        if (d.indexOf('0') === 0) { d = '92' + d.slice(1); }
        else if (d.indexOf('3') === 0) { d = '92' + d; }
        d = d.slice(0, 12);
        if (d.length <= 2) { return d ? '+' + d : ''; }
        if (d.length <= 5) { return '+' + d.slice(0, 2) + ' ' + d.slice(2); }
        return '+' + d.slice(0, 2) + ' ' + d.slice(2, 5) + ' ' + d.slice(5);
    }

    MS.fmtCnic = fmtCnic;
    MS.fmtPhone = fmtPhone;

    function debounce(fn, ms) {
        var t;
        return function () {
            var args = arguments, self = this;
            clearTimeout(t);
            t = setTimeout(function () { fn.apply(self, args); }, ms);
        };
    }

    /* ---------------- Live filter forms: [data-ms-live] → replaces [data-ms-live-results] ----------------
       The old results stay, dimmed, while new ones load; a spinner sits in the search box. A newer search
       aborts the older request, so a slow stale response can't overwrite fresh results. On failure the old
       results stay and an inline error offers Try again. */
    document.querySelectorAll('form[data-ms-live]').forEach(function (form) {
        var card = form.parentElement;
        var clear = form.querySelector('[data-ms-live-clear]');
        var search = form.querySelector('input[name="q"]');
        var box = search && search.closest('.ms-searchbox, .ms-bigsearch');
        var spin = null;
        if (box) {
            spin = MS.spinner('sm');
            spin.classList.add('ms-live-spin');
            spin.hidden = true;
            box.appendChild(spin);
        }
        var inflight = null;
        var seq = 0;

        function refresh() {
            var params = new URLSearchParams(new FormData(form));
            Array.from(params.keys()).forEach(function (k) {
                var v = params.get(k);
                if (!v || v === 'all' || v === 'any') { params.delete(k); }
            });
            var qs = params.toString();
            var url = form.getAttribute('action') + (qs ? '?' + qs : '');
            var mine = ++seq;
            var target = card.querySelector('[data-ms-live-results]');
            if (!target) { return; }
            if (inflight) { inflight.abort(); }
            inflight = new AbortController();
            if (clear && search) { clear.hidden = !search.value; }
            var work = MS.request(url, { headers: { 'X-Requested-With': 'fetch' }, signal: inflight.signal })
                .then(function (r) { return r.text(); });
            MS.busy(target, work, {
                onShow: function () { target.classList.add('ms-is-loading'); if (spin) { spin.hidden = false; if (clear) { clear.classList.add('is-covered'); } } },
                onHide: function () { if (spin) { spin.hidden = true; if (clear) { clear.classList.remove('is-covered'); } } }
            }).then(function (html) {
                if (mine !== seq) { return; }
                var doc = new DOMParser().parseFromString(html, 'text/html');
                var fresh = doc.querySelector('[data-ms-live-results]');
                if (!fresh) { return; }
                var summary = fresh.querySelector('[data-ms-live-summary], [aria-live]');
                // One announcement per search, through the shared live region
                fresh.querySelectorAll('[aria-live]').forEach(function (el) { el.removeAttribute('aria-live'); });
                target.innerHTML = fresh.innerHTML;
                history.replaceState(null, '', url);
                if (summary) { MS.announce(summary.textContent.replace(/\s+/g, ' ').trim()); }
            }, function (err) {
                if (err.kind === 'aborted' || mine !== seq) { return; }
                MS.inlineError(target, {
                    text: 'Results didn’t update. ' + MS.failureText(err),
                    retry: function () { refresh(); if (search) { search.focus(); } }
                });
            });
        }

        form.addEventListener('input', debounce(function (e) { if (e.target.matches('input')) { refresh(); } }, 250));
        form.addEventListener('change', function (e) { if (e.target.matches('select')) { refresh(); } });
        form.addEventListener('submit', function (e) { e.preventDefault(); refresh(); });
        if (clear) {
            clear.addEventListener('click', function (e) {
                e.preventDefault();
                search.value = '';
                search.focus();
                refresh();
            });
        }
    });

    /* ---------------- Tabs: [data-ms-tabs] with role=tab buttons controlling tabpanels ---------------- */
    document.querySelectorAll('[data-ms-tabs]').forEach(function (box) {
        var tabs = Array.from(box.querySelectorAll('[role="tab"]'));
        function select(tab) {
            tabs.forEach(function (t) {
                var on = t === tab;
                t.setAttribute('aria-selected', on ? 'true' : 'false');
                t.tabIndex = on ? 0 : -1;
                var panel = document.getElementById(t.getAttribute('aria-controls'));
                if (panel) { panel.hidden = !on; }
            });
        }
        tabs.forEach(function (tab, i) {
            tab.addEventListener('click', function () { select(tab); });
            tab.addEventListener('keydown', function (e) {
                var n = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
                if (!n) { return; }
                var next = tabs[(i + n + tabs.length) % tabs.length];
                select(next);
                next.focus();
            });
        });
        var wanted = location.hash && box.querySelector('[role="tab"][aria-controls="panel-' + location.hash.slice(1) + '"]');
        if (wanted) { select(wanted); }
    });

    /* ---------------- Phone formatting on any [data-ms-format="phone"] / "cnic" ---------------- */
    document.addEventListener('input', function (e) {
        var kind = e.target.getAttribute && e.target.getAttribute('data-ms-format');
        if (kind === 'phone') { e.target.value = fmtPhone(e.target.value); }
        else if (kind === 'cnic') { e.target.value = fmtCnic(e.target.value); }
    });

    /* ---------------- Patient form (PatientForm artboard) ----------------
       Formats CNIC and mobile as you type, validates on blur, runs the duplicate
       check and disables both save buttons until the form is valid. */
    (function () {
        var form = document.querySelector('[data-ms-patient-form]');
        if (!form) { return; }

        var checkUrl = form.getAttribute('data-check-url');
        var patientId = form.getAttribute('data-patient-id') || '0';
        var name = form.querySelector('[data-ms-check="name"]');
        var cnic = form.querySelector('[data-ms-check="cnic"]');
        var phone = form.querySelector('[data-ms-check="phone"]');
        var why = document.getElementById('pf-why');
        var saves = form.querySelectorAll('[data-ms-save]');
        var dup = { found: false, cnic: '' };
        var touched = { name: !!name.value, cnic: !!cnic.value, phone: !!phone.value };
        var dupBox = document.querySelector('[data-ms-dup]');

        function rules() {
            var n = name.value.trim();
            var c = cnic.value;
            var p = phone.value;
            var cDigits = digits(c).length;
            return {
                name: { ok: n.length >= 3 && /^[A-Za-z .'-]+$/.test(n), err: n ? 'Use letters only, at least 3 characters' : 'Full name is required', okMsg: 'Looks good' },
                cnic: { ok: /^\d{5}-\d{7}-\d$/.test(c), err: c ? 'Use 12345-1234567-1 (13 digits, ' + cDigits + ' entered)' : 'CNIC is required', okMsg: 'Valid CNIC format', warn: dup.found && dup.cnic === c ? 'This CNIC already belongs to a patient' : '' },
                phone: { ok: /^\+92 3\d{2} \d{7}$/.test(p), err: p ? 'Use +92 3XX XXXXXXX (10 digits after +92)' : 'Mobile is required', okMsg: 'Valid Pakistani mobile' }
            };
        }

        function paint(input, key, r) {
            var msg = document.getElementById(input.getAttribute('aria-describedby'));
            input.classList.remove('is-ok', 'is-error', 'is-warn');
            msg.classList.remove('is-ok', 'is-error', 'is-warn');
            if (!touched[key]) {
                msg.textContent = msg.getAttribute('data-hint');
                input.setAttribute('aria-invalid', 'false');
                return;
            }
            if (r.warn) {
                input.classList.add('is-warn'); msg.classList.add('is-warn');
                msg.textContent = r.warn; input.setAttribute('aria-invalid', 'true');
            } else if (r.ok) {
                input.classList.add('is-ok'); msg.classList.add('is-ok');
                msg.textContent = '✓ ' + r.okMsg; input.setAttribute('aria-invalid', 'false');
            } else {
                input.classList.add('is-error'); msg.classList.add('is-error');
                msg.textContent = r.err; input.setAttribute('aria-invalid', 'true');
            }
        }

        function showDup(state) {
            dupBox.querySelectorAll('[data-ms-dup-state]').forEach(function (el) {
                el.hidden = el.getAttribute('data-ms-dup-state') !== state;
            });
        }

        function update() {
            var r = rules();
            paint(name, 'name', r.name);
            paint(cnic, 'cnic', r.cnic);
            paint(phone, 'phone', r.phone);
            var problems = [];
            if (!r.name.ok) { problems.push('name'); }
            if (!r.cnic.ok) { problems.push('CNIC'); }
            if (r.cnic.warn) { problems.push('duplicate CNIC'); }
            if (!r.phone.ok) { problems.push('mobile'); }
            var valid = problems.length === 0;
            saves.forEach(function (b) { b.disabled = !valid; });
            why.hidden = valid;
            why.textContent = valid ? '' : 'Fix ' + problems.join(', ') + ' to save.';
            if (!r.cnic.ok) { showDup('none'); }
        }

        var checkDup = debounce(function () {
            var value = cnic.value;
            if (!/^\d{5}-\d{7}-\d$/.test(value)) { return; }
            var work = MS.request(checkUrl + '?cnic=' + encodeURIComponent(value) + '&id=' + encodeURIComponent(patientId))
                .then(function (r) { return r.json(); });
            // "Checking…" only if the answer takes longer than the busy delay
            MS.busy(dupBox, work, { onShow: function () { if (cnic.value === value) { showDup('checking'); } } })
                .then(function (res) {
                    if (cnic.value !== value) { return; }
                    dup = { found: !!res.found, cnic: value };
                    if (res.found) {
                        dupBox.querySelector('[data-ms-dup-name]').textContent = res.name;
                        dupBox.querySelector('[data-ms-dup-mr]').textContent = res.mrNumber;
                        dupBox.querySelector('[data-ms-dup-link]').setAttribute('href', '/patient/profile?id=' + res.id);
                        showDup('found');
                    } else {
                        showDup('clear');
                    }
                    update();
                })
                .catch(function () {
                    // The server re-checks on save, so this is a heads-up, not a blocker
                    if (cnic.value === value) { showDup('error'); }
                });
        }, 200);

        name.addEventListener('input', update);
        cnic.addEventListener('input', function () { cnic.value = fmtCnic(cnic.value); dup.found = false; update(); checkDup(); });
        phone.addEventListener('input', function () { phone.value = fmtPhone(phone.value); update(); });
        [['name', name], ['cnic', cnic], ['phone', phone]].forEach(function (pair) {
            pair[1].addEventListener('blur', function () { touched[pair[0]] = true; update(); });
        });

        // Age hint under the date of birth
        var dob = form.querySelector('[data-ms-age]');
        if (dob) {
            dob.addEventListener('change', function () {
                var msg = document.getElementById(dob.getAttribute('data-ms-age'));
                if (!dob.value) { msg.textContent = 'Used to show the patient’s age'; return; }
                var b = new Date(dob.value), t = new Date();
                var age = t.getFullYear() - b.getFullYear();
                if (t.getMonth() < b.getMonth() || (t.getMonth() === b.getMonth() && t.getDate() < b.getDate())) { age--; }
                msg.textContent = age >= 0 ? 'Age ' + age : 'Date can’t be in the future';
            });
        }

        form.addEventListener('submit', function (e) {
            touched = { name: true, cnic: true, phone: true };
            update();
            if (Array.prototype.some.call(saves, function (b) { return b.disabled; })) { e.preventDefault(); }
        });

        if (cnic.value) { checkDup(); }
        update();
    })();

    /* ---------------- Staff form: role cards show the doctor / receptionist extras ---------------- */
    document.querySelectorAll('[data-ms-staff-form]').forEach(function (form) {
        function sync() {
            var picked = form.querySelector('[data-ms-staff-role]:checked');
            var role = picked ? picked.value : '';
            form.querySelectorAll('[data-ms-role-extra]').forEach(function (box) {
                var on = box.getAttribute('data-ms-role-extra') === role;
                box.hidden = !on;
                // Hidden extras are not submitted
                box.querySelectorAll('input, select').forEach(function (el) { el.disabled = !on; });
            });
        }
        form.addEventListener('change', function (e) {
            if (e.target.matches('[data-ms-staff-role]')) { sync(); }
        });
        sync();
    });

    /* ---------------- Row "more actions" menus: float above the scrolling table ---------------- */
    function closeFloating() {
        document.querySelectorAll('[data-ms-rowmenu][aria-expanded="true"]').forEach(function (btn) {
            btn.setAttribute('aria-expanded', 'false');
            var m = document.getElementById(btn.getAttribute('aria-controls'));
            if (m) { m.hidden = true; }
        });
    }
    document.addEventListener('click', function (e) {
        var btn = e.target.closest('[data-ms-rowmenu]');
        if (!btn) { return; }
        var menu = document.getElementById(btn.getAttribute('aria-controls'));
        if (!menu || menu.hidden) { return; }
        // theme.js has opened it; place it under (or above) the button in the viewport
        menu.classList.add('ms-menu--float');
        var r = btn.getBoundingClientRect();
        var w = menu.offsetWidth, h = menu.offsetHeight;
        var top = r.bottom + 6;
        if (top + h > window.innerHeight - 8) { top = Math.max(8, r.top - h - 6); }
        menu.style.top = top + 'px';
        menu.style.left = Math.max(8, r.right - w) + 'px';
    });
    window.addEventListener('scroll', closeFloating, true);
    window.addEventListener('resize', closeFloating);

    /* ---------------- Copy buttons: [data-ms-copy="input-id"] ---------------- */
    document.addEventListener('click', function (e) {
        var btn = e.target.closest('[data-ms-copy]');
        if (!btn) { return; }
        var input = document.getElementById(btn.getAttribute('data-ms-copy'));
        if (!input) { return; }
        input.select();
        var done = function () { if (window.MediSlot && MediSlot.toast) { MediSlot.toast('success', 'Link copied', 'Paste it into a message to the new staff member.'); } };
        if (navigator.clipboard) { navigator.clipboard.writeText(input.value).then(done, function () { document.execCommand('copy'); done(); }); }
        else { document.execCommand('copy'); done(); }
    });

    /* ---------------- Booking wizard keys: Esc = back a step, 1/2/3 = type, Enter = confirm ---------------- */
    (function () {
        var steps = document.querySelector('[data-ms-booking]');
        if (!steps) { return; }
        var typing = function (el) { return el && (el.matches('input, select, textarea') || el.isContentEditable); };
        document.addEventListener('keydown', function (e) {
            if (e.defaultPrevented || e.ctrlKey || e.metaKey || e.altKey) { return; }
            if (document.querySelector('.ms-modal-backdrop:not([hidden])')) { return; }
            if (e.key === 'Escape' && !document.querySelector('[data-ms-menu-button][aria-expanded="true"]')) {
                var back = steps.getAttribute('data-back');
                if (back) { window.location.href = back; }
                return;
            }
            if (typing(e.target)) { return; }
            var card = document.querySelector('[data-ms-key="' + e.key + '"]');
            if (card) { e.preventDefault(); card.click(); return; }
            if (e.key === 'Enter') {
                var form = document.querySelector('[data-ms-confirm-form]');
                var btn = form && form.querySelector('[data-ms-submit-once]');
                if (btn && !btn.disabled && btn.getAttribute('aria-disabled') !== 'true' && !e.target.closest('a, button')) { e.preventDefault(); form.requestSubmit(btn); }
            }
        });
    })();

    /* Submit-once for every POST form (and [data-ms-submit-once], kept for compatibility) lives in theme.js › Loading. */

    /* ---------------- Doctors › weekly availability grid ---------------- */
    document.querySelectorAll('[data-ms-availability]').forEach(function (form) {
        var save = form.querySelector('[data-ms-av-save]');
        var reset = form.querySelector('[data-ms-av-reset]');
        var summary = form.querySelector('[data-ms-av-summary]');
        var warn = form.querySelector('[data-ms-av-warn]');
        var warnText = form.querySelector('[data-ms-av-warn-text]');
        var len = form.querySelector('select[name="SlotMinutes"]');
        var booked = Number(form.getAttribute('data-booked')) || 0;

        function update() {
            var changes = 0, open = 0;
            form.querySelectorAll('.ms-avcell').forEach(function (cell) {
                var box = cell.querySelector('input[type="checkbox"]');
                if (!box) { return; }
                if (box.checked) { open++; }
                if (cell.classList.contains('is-locked')) { return; }
                var changed = (box.checked ? '1' : '0') !== box.getAttribute('data-initial');
                if (changed) { changes++; }
                cell.classList.toggle('is-changed', changed);
                cell.title = box.checked ? 'Click to close' : 'Click to open';
                cell.querySelector('.ms-avcell__text').textContent = box.checked ? (changed ? 'Open •' : 'Open') : (changed ? 'Closed •' : '—');
            });
            if (len && len.value !== len.getAttribute('data-initial')) { changes++; }
            var perHour = 60 / (Number(len && len.value) || 30);
            if (summary) {
                summary.textContent = (open * perHour) + ' slots open this week · ' + booked + ' already booked' +
                    (changes ? ' · ' + changes + ' unsaved change' + (changes > 1 ? 's' : '') : '');
            }
            if (save) {
                save.disabled = changes === 0;
                MS.setButtonText(save, changes ? 'Save ' + changes + ' change' + (changes > 1 ? 's' : '') : 'Save changes');
            }
            if (reset) { reset.disabled = changes === 0; }
        }

        form.addEventListener('change', function () { if (warn) { warn.hidden = true; } update(); });
        form.addEventListener('click', function (e) {
            var locked = e.target.closest('[data-ms-locked]');
            if (locked && warn) { warnText.textContent = locked.getAttribute('data-ms-locked'); warn.hidden = false; }
        });
        form.addEventListener('reset', function () { setTimeout(function () { if (warn) { warn.hidden = true; } update(); }, 0); });
        update();
    });
    /* ---------------- Dialog forms that need a choice (cancel reason, reschedule time) ---------------- */
    document.querySelectorAll('form[data-ms-needs-choice]').forEach(function (form) {
        var submit = form.querySelector('[data-ms-choice-submit]');
        if (!submit) { return; }
        var template = submit.getAttribute('data-ms-choice-template');
        form.addEventListener('change', function (e) {
            if (e.target.type !== 'radio') { return; }
            submit.disabled = false;
            if (template) { MS.setButtonText(submit, template.replace('{label}', e.target.getAttribute('data-label') || e.target.value)); }
        });
    });

    /* ---------------- GET forms that apply on change (queue doctor picker) ---------------- */
    document.querySelectorAll('form[data-ms-autosubmit]').forEach(function (form) {
        form.addEventListener('change', function (e) {
            form.submit();
            // The page is reloading; after the busy delay show that beside a picker, or dim the form
            // (bill extras). The next page replaces it.
            if (form.hasAttribute('aria-busy')) { return; }
            var spin = null;
            if (e.target.matches('select')) {
                spin = MS.spinner('sm');
                spin.classList.add('ms-autosubmit-spin');
                spin.hidden = true;
                e.target.insertAdjacentElement('afterend', spin);
            }
            MS.busy(form, new Promise(function () { }), spin ? { onShow: function () { spin.hidden = false; } } : null);
        });
    });
    window.addEventListener('pageshow', function (e) {
        if (!e.persisted) { return; }
        document.querySelectorAll('.ms-autosubmit-spin').forEach(function (s) { s.remove(); });
        document.querySelectorAll('form[data-ms-autosubmit][aria-busy]').forEach(function (f) {
            f.removeAttribute('aria-busy'); f.classList.remove('ms-is-loading'); f.__msBusyCount = 0; f.__msShownAt = 0;
        });
    });
    /* ---------------- Page shortcuts: [data-ms-shortcut="n"] (dashboard N / B) ---------------- */
    document.addEventListener('keydown', function (e) {
        if (e.ctrlKey || e.metaKey || e.altKey || e.defaultPrevented) { return; }
        var t = e.target;
        if (t.closest('input, textarea, select, [contenteditable="true"]') || document.querySelector('.ms-modal-backdrop:not([hidden]), .ms-drawer:not([hidden])')) { return; }
        var link = document.querySelector('[data-ms-shortcut="' + e.key.toLowerCase() + '"]');
        if (link && link.href) { e.preventDefault(); window.location.href = link.href; }
    });

    /* ---------------- Visit record: "Add medicine" clones <template id="ms-rx-row">, [#] → next index ---------------- */
    document.querySelectorAll('[data-ms-rx-add]').forEach(function (btn) {
        var tpl = document.getElementById('ms-rx-row');
        var rows = document.querySelector('[data-ms-rx-rows]');
        if (!tpl || !rows) { btn.hidden = true; return; }
        btn.addEventListener('click', function () {
            var index = rows.children.length;
            var html = tpl.innerHTML.replace(/\[#\]/g, '[' + index + ']');
            rows.insertAdjacentHTML('beforeend', html);
            var first = rows.lastElementChild && rows.lastElementChild.querySelector('input');
            if (first) { first.focus(); }
        });
    });

    /* ---------------- Printable invoice: [data-ms-print] button, [data-ms-autoprint] opens the dialog ---------------- */
    document.querySelectorAll('[data-ms-print]').forEach(function (btn) {
        btn.addEventListener('click', function () { window.print(); });
    });
    if (document.querySelector('[data-ms-autoprint="true"]')) {
        window.addEventListener('load', function () { setTimeout(function () { window.print(); }, 300); });
    }

    /* ---------------- Notification centre: top-bar slide-over loaded from /notification/panel ----------------
       Links [data-ms-panel-nav] and forms [data-ms-panel-form] inside it reload the panel in place;
       without JS the same links go to /notification/index. */
    var drawer = document.querySelector('[data-ms-drawer]');
    var drawerBody = drawer && drawer.querySelector('[data-ms-drawer-body]');
    var drawerOpener = null;

    function syncUnread() {
        var root = drawerBody && drawerBody.querySelector('[data-ms-unread]');
        if (!root) { return; }
        var n = parseInt(root.getAttribute('data-ms-unread'), 10) || 0;
        document.querySelectorAll('.ms-topbar__alerts').forEach(function (bell) {
            var badge = bell.querySelector('.ms-count');
            if (n > 0) {
                if (!badge) { badge = document.createElement('span'); badge.className = 'ms-count'; bell.appendChild(badge); }
                badge.textContent = n;
            } else if (badge) { badge.remove(); }
            bell.setAttribute('aria-label', 'Notifications, ' + n + ' unread');
        });
        document.querySelectorAll('.ms-nav__link[href="/notification/index"]').forEach(function (link) {
            var count = link.querySelector('.ms-nav__count');
            if (n > 0) {
                if (!count) { count = document.createElement('span'); count.className = 'ms-nav__count'; link.appendChild(count); }
                count.textContent = n;
            } else if (count) { count.remove(); }
        });
    }

    /* Loading in place: the first open shows the panel's header over skeleton rows (template
       #ms-drawer-skeleton in _Layout); later reloads keep the list, dimmed. Failures keep whatever is
       there and add an inline error with Try again. */
    var panelCtl = null;
    var panelUrl = '/notification/panel';

    function focusPanelHead() {
        var h = drawerBody.querySelector('#nc-h');
        if (h) { h.focus(); }
    }

    function panelShell() {
        var tpl = document.getElementById('ms-drawer-skeleton');
        drawerBody.innerHTML = '';
        if (tpl) { drawerBody.appendChild(tpl.content.cloneNode(true)); }
        return drawerBody.querySelector('[data-ms-drawer-slot]') || drawerBody;
    }

    function loadPanel(url, init) {
        if (panelCtl) { panelCtl.abort(); }
        panelCtl = new AbortController();
        var isGet = !init || !init.method || init.method === 'GET';
        var hasContent = !!drawerBody.querySelector('.ms-nc[data-ms-panel-url]');
        var list = function () { return drawerBody.querySelector('.ms-nc__list'); };
        var work = MS.request(url, Object.assign({ headers: { 'X-Requested-With': 'fetch' }, signal: panelCtl.signal }, init || {}))
            .then(function (r) {
                // Signed out meanwhile: the full page handles the redirect to sign-in
                if (r.redirected && r.url.indexOf('/notification/') === -1) { var e = new Error('redirected'); e.kind = 'redirect'; throw e; }
                return r.text();
            });
        return MS.busy(drawerBody, work, {
            onShow: function () {
                if (hasContent) { var l = list(); if (l) { l.classList.add('ms-is-loading'); } }
                else { panelShell(); focusPanelHead(); }
            },
            onHide: function () { var l = list(); if (l) { l.classList.remove('ms-is-loading'); } }
        }).then(function (html) {
            drawerBody.innerHTML = html;
            var rootEl = drawerBody.querySelector('[data-ms-panel-url]');
            if (rootEl) { panelUrl = rootEl.getAttribute('data-ms-panel-url'); }
            syncUnread();
            if (hasContent) { MS.announce('Notifications updated'); }
            return true;
        }, function (err) {
            if (err.kind === 'aborted') { return false; }
            if (err.kind === 'redirect') { window.location.href = '/notification/index'; return false; }
            var slot = drawerBody.querySelector('.ms-nc__list') || panelShell();
            if (slot.hasAttribute('data-ms-drawer-slot')) { slot.innerHTML = ''; }
            // A failed POST (mark read) is not re-sent: Try again reloads the panel to show what stuck.
            MS.inlineError(slot, {
                text: (isGet ? 'Notifications didn’t load. ' : 'That change wasn’t saved. ') + MS.failureText(err),
                retry: function () { loadPanel(isGet ? url : panelUrl).then(function (ok) { if (ok) { focusPanelHead(); } }); },
                link: { label: 'Open the notifications page', href: '/notification/index' }
            });
            return false;
        });
    }

    function closeDrawer() {
        if (!drawer || drawer.hidden) { return; }
        drawer.hidden = true;
        document.body.classList.remove('ms-noscroll');
        if (drawerOpener) { drawerOpener.focus(); }
    }

    if (drawer && drawerBody) {
        // Delegated, so openers added later (a toast's "View notifications") work too.
        document.addEventListener('click', function (e) {
            var opener = e.target.closest('[data-ms-drawer-open]');
            if (!opener || drawer.contains(opener)) { return; }
            if (e.ctrlKey || e.metaKey || e.shiftKey) { return; }
            e.preventDefault();
            var toastEl = opener.closest('.ms-toast');
            drawerOpener = toastEl ? document.querySelector('.ms-topbar [data-ms-drawer-open]') || opener : opener;
            if (toastEl && toastEl.parentNode) { toastEl.parentNode.removeChild(toastEl); }
            drawer.hidden = false;
            document.body.classList.add('ms-noscroll');
            loadPanel(opener.getAttribute('data-ms-drawer-open')).then(function (ok) {
                if (ok || !drawerBody.contains(document.activeElement)) { focusPanelHead(); }
            });
        });
        drawer.addEventListener('click', function (e) {
            if (e.target.closest('[data-ms-drawer-close]')) { e.preventDefault(); closeDrawer(); return; }
            var link = e.target.closest('a[data-ms-panel-nav]');
            if (link) { e.preventDefault(); loadPanel(link.getAttribute('href')); }
        });
        drawer.addEventListener('submit', function (e) {
            var form = e.target.closest('form[data-ms-panel-form]');
            if (!form) { return; }
            e.preventDefault();
            var data = new FormData(form);
            if ((form.getAttribute('method') || 'get').toLowerCase() === 'get') {
                loadPanel(form.getAttribute('action') + '?' + new URLSearchParams(data).toString());
            } else {
                loadPanel(form.getAttribute('action'), { method: 'POST', body: data });
            }
        });
        drawer.addEventListener('change', function (e) {
            var form = e.target.closest('form[data-ms-panel-form][data-ms-autosubmit]');
            if (form) { form.requestSubmit(); }
        });
        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape' && !drawer.hidden) { closeDrawer(); }
        });
    }
})();
