// Theme of the page: mode (light / dark), colour palette and decor (Setari -> Teme, Setari afisare -> Tema mea).
// The server decides: the root of the page carries data-theme / data-palette / data-decor (App.razor) and the layout carries the same values in #theme-data
// (the theme of the signed-in user: own choice, else the global theme set by the administrator). This script
//  - writes them back when Blazor's enhanced navigation (which patches the document) drops them,
//  - adopts the theme of the account at every navigation (the application may have changed the global theme),
//  - switches the mode from the button of the top bar ([data-theme-toggle]) at once and saves it on the account (POST /api/tema/mod),
//  - exposes themeState.set(mode, palette, decor) for Setari afisare, after the account was saved.
(() => {
    const root = document.documentElement;
    let state = { mode: root.getAttribute("data-theme") === "dark" ? "dark" : "light", palette: root.getAttribute("data-palette") || "", decor: root.getAttribute("data-decor") || "" };

    function enforce() {
        if (state.mode === "dark") { if (root.getAttribute("data-theme") !== "dark") root.setAttribute("data-theme", "dark"); }
        else if (root.hasAttribute("data-theme")) root.removeAttribute("data-theme");
        if (state.palette) { if (root.getAttribute("data-palette") !== state.palette) root.setAttribute("data-palette", state.palette); }
        else if (root.hasAttribute("data-palette")) root.removeAttribute("data-palette");
        if (state.decor) { if (root.getAttribute("data-decor") !== state.decor) root.setAttribute("data-decor", state.decor); }
        else if (root.hasAttribute("data-decor")) root.removeAttribute("data-decor");
        // The shell of the page carries the palette rendered by the server: left as it is, it keeps the old colours inside the application until the next page load.
        const shell = document.querySelector(".app-shell");
        if (shell && (shell.getAttribute("data-palette") || "") !== state.palette) shell.setAttribute("data-palette", state.palette);
    }

    function reflect() {
        const dark = state.mode === "dark";
        document.querySelectorAll("[data-theme-toggle]").forEach((button) => {
            button.setAttribute("aria-pressed", dark ? "true" : "false");
            const label = dark ? "Treci la tema luminoasă" : "Treci la tema întunecată";
            if (button.getAttribute("aria-label") !== label) { button.setAttribute("aria-label", label); button.setAttribute("title", label); }
        });
    }

    function adoptThemeOfAccount() {
        const data = document.getElementById("theme-data");
        if (!data) return;
        state = { mode: data.dataset.mode === "dark" ? "dark" : "light", palette: data.dataset.palette || "", decor: !data.dataset.decor || data.dataset.decor === "none" ? "" : data.dataset.decor };
        enforce();
        reflect();
    }

    function saveMode(mode) {
        try {
            fetch("/api/tema/mod", { method: "POST", credentials: "same-origin", headers: { "Content-Type": "application/json", "X-BlazorStoc-Tema": "1" }, body: JSON.stringify({ mode }) })
                .catch(() => { /* the choice lasts until the next page load */ });
        } catch (error) { /* no fetch: the same */ }
    }

    window.themeState = {
        set(mode, palette, decor) {
            state = { mode: mode === "dark" ? "dark" : "light", palette: palette || "", decor: !decor || decor === "none" ? "" : decor };
            enforce();
            reflect();
        }
    };

    document.addEventListener("click", (event) => {
        if (event.target instanceof Element && event.target.closest("[data-theme-toggle]")) {
            event.preventDefault();
            state = { ...state, mode: state.mode === "dark" ? "light" : "dark" };
            enforce();
            reflect();
            saveMode(state.mode);
        }
    });
    // The attribute is written back at once when a navigation removes it.
    new MutationObserver(() => { enforce(); reflect(); }).observe(root, { attributes: true, attributeFilter: ["data-theme", "data-palette", "data-decor"] });
    // The top bar is drawn again by Blazor (navigation, reconnection): the state of the button is written back.
    new MutationObserver(reflect).observe(document.body, { childList: true, subtree: true });
    document.addEventListener("DOMContentLoaded", () => { adoptThemeOfAccount(); });
    if (window.Blazor && Blazor.addEventListener) Blazor.addEventListener("enhancedload", () => { adoptThemeOfAccount(); });
    adoptThemeOfAccount();
    enforce();
    reflect();
})();
