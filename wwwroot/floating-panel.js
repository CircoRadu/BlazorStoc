// Floating panels: every element with the class "floating-panel" (a panel that floats over the page next to its button: the gear of a table, the menu of the account ...) stays whole in the
// visible area. The panel keeps its own place (left/top, or the place under its button); this script only moves it back in (CSS translate) when a part of it would go over an edge of the
// window, so a change here applies to every floating panel at once. It acts when the panel appears, when its size changes (a message, a new scale) and when the window is resized or
// scrolled. The CSS of the class (wwwroot/app.css) limits the panel to the window and makes it scroll inside when the window is lower than the panel itself.
(function () {
    'use strict';
    var MARGIN = 8, SELECTOR = '.floating-panel';
    var observed = new WeakSet(), queued = false, resizeObserver = null;

    function fit(panel) {
        if (!panel.isConnected) return;
        panel.style.translate = '';
        var rect = panel.getBoundingClientRect();
        if (rect.width === 0 && rect.height === 0) return;
        var width = document.documentElement.clientWidth, height = document.documentElement.clientHeight, dx = 0, dy = 0;
        if (rect.bottom > height - MARGIN) dy = height - MARGIN - rect.bottom;
        if (rect.top + dy < MARGIN) dy = MARGIN - rect.top;
        if (rect.right > width - MARGIN) dx = width - MARGIN - rect.right;
        if (rect.left + dx < MARGIN) dx = MARGIN - rect.left;
        if (dx !== 0 || dy !== 0) panel.style.translate = Math.round(dx) + 'px ' + Math.round(dy) + 'px';
    }

    function fitAll() { queued = false; document.querySelectorAll(SELECTOR).forEach(fit); }
    function schedule() { if (!queued) { queued = true; requestAnimationFrame(fitAll); } }

    function watch(panel) {
        if (observed.has(panel)) return;
        observed.add(panel);
        if (resizeObserver) resizeObserver.observe(panel);
        schedule();
    }

    function scan(root) {
        if (root.nodeType !== 1) return;
        if (root.matches(SELECTOR)) watch(root);
        root.querySelectorAll(SELECTOR).forEach(watch);
    }

    function start() {
        if (typeof ResizeObserver !== 'undefined') resizeObserver = new ResizeObserver(schedule);
        document.querySelectorAll(SELECTOR).forEach(watch);
        new MutationObserver(function (mutations) {
            for (var i = 0; i < mutations.length; i++) mutations[i].addedNodes.forEach(scan);
        }).observe(document.body, { childList: true, subtree: true });
        window.addEventListener('resize', schedule);
        window.addEventListener('scroll', schedule, true);
    }

    window.floatingPanels = { fit: fitAll };
    if (document.body) start(); else document.addEventListener('DOMContentLoaded', start);
})();
