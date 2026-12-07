// Mobile sidebar toggle
document.addEventListener('click', function (e) {
    if (e.target.closest('[data-sidebar-toggle]')) {
        document.body.classList.toggle('sidebar-open');
    }
});
