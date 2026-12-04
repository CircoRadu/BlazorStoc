// Pontaj lunar: the "brush". The type of day chosen in the legend becomes the cursor; a left click on a cell of the grid or a drag over cells of ONE employee hands the range
// to the page (ApplyBrushAsync). Only the end of the drag goes to the server, the marking while dragging is local. Esc or a right click puts the brush down.
let dotnet = null, bound = false, brush = 0, drag = null;

const grid = () => document.querySelector('.pontaj-grid');
const cellOf = target => (target && target.closest ? target.closest('.pontaj-grid td[data-emp]') : null);

function mark(emp, a, b) {
    const low = Math.min(a, b), high = Math.max(a, b);
    for (const cell of document.querySelectorAll('.pontaj-grid td[data-emp]')) {
        const day = Number(cell.dataset.day);
        cell.classList.toggle('pontaj-brush-sel', cell.dataset.emp === emp && day >= low && day <= high);
    }
}

function clearMarks() { for (const cell of document.querySelectorAll('.pontaj-brush-sel')) cell.classList.remove('pontaj-brush-sel'); }

function onDown(event) {
    if (!brush || event.button !== 0) return;
    const cell = cellOf(event.target);
    if (!cell) return;
    event.preventDefault();
    const day = Number(cell.dataset.day);
    drag = { emp: cell.dataset.emp, start: day, current: day };
    mark(drag.emp, day, day);
}

function onOver(event) {
    if (!drag) return;
    const cell = cellOf(event.target);
    if (!cell || cell.dataset.emp !== drag.emp) return;
    drag.current = Number(cell.dataset.day);
    mark(drag.emp, drag.start, drag.current);
}

function onUp() {
    if (!drag) return;
    const done = drag;
    drag = null;
    clearMarks();
    if (dotnet) dotnet.invokeMethodAsync('ApplyBrushAsync', Number(done.emp), Math.min(done.start, done.current), Math.max(done.start, done.current));
}

function onKey(event) {
    if (event.key === 'Escape' && brush && dotnet) { drag = null; clearMarks(); dotnet.invokeMethodAsync('CancelBrush'); }
}

function onMenu(event) {
    if (!brush || !cellOf(event.target)) return;
    event.preventDefault();
    drag = null; clearMarks();
    if (dotnet) dotnet.invokeMethodAsync('CancelBrush');
}

export function init(reference) {
    dotnet = reference;
    if (bound) return;
    bound = true;
    document.addEventListener('mousedown', onDown, true);
    document.addEventListener('mouseover', onOver);
    document.addEventListener('mouseup', onUp);
    document.addEventListener('keydown', onKey);
    document.addEventListener('contextmenu', onMenu);
}

// typeId 0 = no brush. chipId = the element of the legend of that type: the cursor is drawn from its colours and its code.
export function sync(typeId, chipId) {
    brush = typeId || 0;
    const g = grid();
    if (!g) return;
    g.classList.toggle('pontaj-brushing', brush !== 0);
    const chip = brush ? document.getElementById(chipId) : null;
    if (!chip) { g.style.cursor = ''; return; }
    const style = getComputedStyle(chip);
    // The cursor is drawn at the density of the screen (1x and 2x bitmaps, the browser takes the right one), so its colours stay as full as the chips of the legend and not washed out by scaling.
    const draw = scale => {
        const canvas = document.createElement('canvas');
        canvas.width = 26 * scale; canvas.height = 18 * scale;   // smaller than a cell of the grid (34 x 30 px), so the cursor never hides the neighbours
        const ctx = canvas.getContext('2d');
        ctx.scale(scale, scale);
        const path = () => { ctx.beginPath(); if (ctx.roundRect) ctx.roundRect(1, 1, 24, 16, 4); else ctx.rect(1, 1, 24, 16); };
        path(); ctx.fillStyle = '#ffffff'; ctx.fill();
        path(); ctx.fillStyle = style.backgroundColor; ctx.fill();
        path(); ctx.lineWidth = 1; ctx.strokeStyle = style.color; ctx.stroke();
        ctx.fillStyle = style.color; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
        if (chip.id === 'pontaj-chip-eraser') {   // the tool that deletes is drawn as a trash can (lid, handle, body with two lines), not as a letter
            ctx.save(); ctx.translate(13, 9.5); ctx.lineWidth = 1.5; ctx.strokeStyle = style.color; ctx.lineCap = 'round'; ctx.lineJoin = 'round';
            ctx.beginPath(); ctx.moveTo(-6, -4.5); ctx.lineTo(6, -4.5); ctx.moveTo(-2, -4.5); ctx.lineTo(-2, -6.5); ctx.lineTo(2, -6.5); ctx.lineTo(2, -4.5); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(-4.5, -4.5); ctx.lineTo(-3.8, 6); ctx.lineTo(3.8, 6); ctx.lineTo(4.5, -4.5); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(-1.3, -1); ctx.lineTo(-1.3, 3.2); ctx.moveTo(1.3, -1); ctx.lineTo(1.3, 3.2); ctx.stroke();
            ctx.restore();
        } else { ctx.font = "700 12px " + (style.fontFamily || 'sans-serif'); ctx.fillText(chip.dataset.code || chip.innerText.trim(), 13, 9.5); }
        return canvas.toDataURL('image/png');
    };
    g.style.cursor = 'image-set(url(' + draw(1) + ') 1x, url(' + draw(2) + ') 2x) 13 9, crosshair';
}
