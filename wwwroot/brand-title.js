// The title of the tab ends with " · BlazorStoc" on every page; once the administrator saved the name of the firm (Setari -> Firma) the tab shows the name of the firm instead.
// The page puts the displayed name in #brand-data (data-name); the title the page set is kept in <html data-raw-title> for the reports of errors and proposals, which describe a page by its
// fixed title. The title is only written when it differs from what it should be, so the observer never feeds itself.
(function () {
    const suffix = ' · BlazorStoc';
    let lastShown = null;

    function apply() {
        const data = document.getElementById('brand-data');
        const name = data && data.dataset.name ? data.dataset.name : '';
        const root = document.documentElement;
        const title = document.title;
        let raw = root.dataset.rawTitle;
        if (title !== lastShown) {
            // The page set a new title (navigation); remember it as the fixed one.
            raw = title;
            root.dataset.rawTitle = raw;
        }
        if (!raw) return;
        const target = raw.endsWith(suffix) && name ? raw.slice(0, -suffix.length) + ' · ' + name : raw;
        lastShown = target;
        if (document.title !== target) document.title = target;
    }

    new MutationObserver(apply).observe(document.documentElement, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['data-name'] });
    apply();
})();
