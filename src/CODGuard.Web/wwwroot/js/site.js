// Light / dark mode. _Layout.cshtml sets the mode before the page is drawn; this handles the button,
// remembers the choice in this browser, and tells the charts to redraw ("themechange").
(function () {
    const root = document.documentElement;

    function setMode(mode) {
        if (root.getAttribute('data-bs-theme') === mode) return;
        root.setAttribute('data-bs-theme', mode);
        document.dispatchEvent(new Event('themechange'));
    }

    document.getElementById('themeToggle')?.addEventListener('click', () => {
        const mode = root.getAttribute('data-bs-theme') === 'dark' ? 'light' : 'dark';
        setMode(mode);
        try { localStorage.setItem('codguard-theme', mode); } catch { /* private window: lasts for this page only */ }
    });

    // Paper is white, so print in light mode and switch back afterwards.
    let before = null;
    addEventListener('beforeprint', () => { before = root.getAttribute('data-bs-theme'); setMode('light'); });
    addEventListener('afterprint', () => { if (before) setMode(before); });
})();
