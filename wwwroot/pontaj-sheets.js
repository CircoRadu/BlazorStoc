// Pontaj, foi generate: print and download of the PDF of the sheets, and the properties of the print remembered in the browser of the user (a convenience only).

// Prints the PDF in a hidden frame, so the page itself is not printed; when the browser does not print a PDF from a frame the PDF opens in a new tab.
export function printPdf(url) {
    const frame = document.createElement('iframe');
    frame.style.cssText = 'position:fixed;right:0;bottom:0;width:0;height:0;border:0;visibility:hidden';
    frame.onload = () => {
        try { frame.contentWindow.focus(); frame.contentWindow.print(); }
        catch (error) { window.open(url, '_blank', 'noopener'); }
        setTimeout(() => frame.remove(), 120000);
    };
    frame.src = url;
    document.body.appendChild(frame);
}

export function downloadPdf(url) {
    const link = document.createElement('a');
    link.href = url;
    link.download = '';
    link.style.display = 'none';
    document.body.appendChild(link);
    link.click();
    link.remove();
}

export function loadOptions() {
    try { return localStorage.getItem('blazorstoc-pontaj-print') || ''; } catch (error) { return ''; }
}

export function saveOptions(json) {
    try { localStorage.setItem('blazorstoc-pontaj-print', json); } catch (error) { /* private window: the choice is simply not remembered */ }
}
