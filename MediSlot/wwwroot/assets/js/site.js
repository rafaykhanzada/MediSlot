/* ==========================================================================
   MediSlot · site.js
   Page-specific scripts.
   ========================================================================== */
(function () {
    'use strict';

    /* ---------------- Sign in: role picker (01 · Login & role selection) ----------------
       The cards only change the form's wording, as in the design: a user's role
       comes from their account. Patient sign-in by one-time code isn't built yet,
       so submitting with "Patient" selected shows a notice instead of posting. */
    var form = document.querySelector('[data-ms-login]');
    if (!form) { return; }

    var cards = form.querySelectorAll('[data-ms-role]');
    var idLabel = form.querySelector('[data-ms-id-label]');
    var idHint = form.querySelector('[data-ms-id-hint]');
    var passwordField = form.querySelector('[data-ms-password-field]');
    var cta = form.querySelector('[data-ms-cta]');
    var toasts = form.querySelector('.ms-toasts');
    var isStaff = true;

    function pick(card) {
        cards.forEach(function (c) { c.setAttribute('aria-pressed', c === card ? 'true' : 'false'); });
        isStaff = card.getAttribute('data-staff') === 'true';
        idLabel.textContent = card.getAttribute('data-id-label');
        idHint.textContent = card.getAttribute('data-id-hint');
        cta.textContent = card.getAttribute('data-cta');
        passwordField.hidden = !isStaff;
    }

    cards.forEach(function (card) {
        card.addEventListener('click', function () { pick(card); });
    });

    form.addEventListener('submit', function (e) {
        if (isStaff) { return; }
        e.preventDefault();
        e.stopImmediatePropagation();
        toasts.innerHTML = '';
        window.MediSlot.toast('info', 'Patient sign-in isn\u2019t available yet', 'Please contact the clinic reception to book or check an appointment.', toasts);
    }, true);
})();
