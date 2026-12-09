// Date field with the mask dd/mm/yyyy (DateField): digits only, the slashes are put in as the user types, and the
// calendar button opens the native picker of the hidden date input next to it. Blazor reads the text on change (blur / Enter).
(() => {
    const maskInput = (input) => {
        const caret = input.selectionStart ?? input.value.length;
        const digitsBeforeCaret = input.value.slice(0, caret).replace(/\D/g, "").length;
        const digits = input.value.replace(/\D/g, "").slice(0, 8);
        let formatted = digits.slice(0, 2);
        if (digits.length > 2) formatted += "/" + digits.slice(2, 4);
        if (digits.length > 4) formatted += "/" + digits.slice(4);
        if (input.value !== formatted) input.value = formatted;
        let position = 0, seen = 0;
        while (position < formatted.length && seen < digitsBeforeCaret) { if (/\d/.test(formatted[position])) seen++; position++; }
        if (formatted[position] === "/" && digitsBeforeCaret > 0) position++;
        try { input.setSelectionRange(position, position); } catch { /* not a text input */ }
    };

    document.addEventListener("input", (event) => {
        const input = event.target instanceof Element ? event.target.closest("input[data-date-mask]") : null;
        if (input && event.inputType !== "deleteContentBackward" && event.inputType !== "deleteContentForward") maskInput(input);
    }, true);

    document.addEventListener("click", (event) => {
        const button = event.target instanceof Element ? event.target.closest("button[data-date-open]") : null;
        if (!button || button.disabled) return;
        const native = button.parentElement?.querySelector("input[type=date]");
        if (!native || native.disabled) return;
        try { native.showPicker(); } catch { /* already open, or the browser refuses without a user gesture */ }
    }, true);
})();
