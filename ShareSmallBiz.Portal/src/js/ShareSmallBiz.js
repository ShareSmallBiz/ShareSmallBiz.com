window.addEventListener('DOMContentLoaded', event => {

    // Enable tooltips globally
    var tooltipTriggerList = [].slice.call(document.querySelectorAll('[data-bs-toggle="tooltip"]'));
    var tooltipList = tooltipTriggerList.map(function (tooltipTriggerEl) {
        return new bootstrap.Tooltip(tooltipTriggerEl);
    });

    // Enable popovers globally
    var popoverTriggerList = [].slice.call(document.querySelectorAll('[data-bs-toggle="popover"]'));
    var popoverList = popoverTriggerList.map(function (popoverTriggerEl) {
        return new bootstrap.Popover(popoverTriggerEl);
    });

    // Activate Bootstrap scrollspy for the sticky nav component
    const navStick = document.body.querySelector('#navStick');
    if (navStick) {
        new bootstrap.ScrollSpy(document.body, {
            target: '#navStick',
            offset: 82,
        });
    }

    // Collapse Navbar
    // Add styling fallback for when a transparent background .navbar-marketing is scrolled
    var navbarCollapse = function() {
        const navbarMarketingTransparentFixed = document.body.querySelector('.navbar-marketing.bg-transparent.fixed-top');
        if (!navbarMarketingTransparentFixed) {
            return;
        }
        if (window.scrollY === 0) {
            navbarMarketingTransparentFixed.classList.remove('navbar-scrolled')
        } else {
            navbarMarketingTransparentFixed.classList.add('navbar-scrolled')
        }

    };
    // Collapse now if page is not at top
    navbarCollapse();
    // Collapse the navbar when page is scrolled
    document.addEventListener('scroll', navbarCollapse);

});

// Tells the site that a profile was opened or one of its links used, once a visit for each.
// data-listing holds the member's ID and data-count what the link does. Nothing about the visitor is sent.
(function () {
    if (!navigator.sendBeacon) return;
    function count(id, what) {
        const key = 'counted-' + id + '-' + what;
        try {
            if (sessionStorage.getItem(key)) return;
            sessionStorage.setItem(key, '1');
        } catch (error) { /* Storage is turned off, so every use counts */ }
        navigator.sendBeacon('/Results/Count', new URLSearchParams({ id: id, what: what }));
    }
    function tapped(event) {
        const link = event.target.closest && event.target.closest('a[data-count]');
        if (link && event.button < 2) count(link.closest('[data-listing]').dataset.listing, link.dataset.count);
    }
    document.addEventListener('click', tapped);
    document.addEventListener('auxclick', tapped); // The middle button opens a new tab
    const profile = document.querySelector('[data-listing][data-view]');
    if (profile) count(profile.dataset.listing, 'view');
})();
