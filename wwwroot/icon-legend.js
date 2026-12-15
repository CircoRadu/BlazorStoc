// Legend of the icons of a table (class icon-legend): every host element `.icon-legend-host` (rendered by Components/Shared/IconLegend.razor, and by Paged above every table) lists, in one unified box,
// the row icons (row-icon NAME) and taken icons (taken-icon NAME) found in the table that follows it. The host is a Blazor element without Blazor children, so the script fills it
// without touching what Blazor manages. data-labels="name=Text|name=Text" overrides the generic text of an icon, data-note adds a closing remark, data-hidden hides the legend, data-scope="list" scans the whole next element (a list of cards) instead of the next table.
(function () {
    const labels = {
        edit: 'Editează', delete: 'Șterge', add: 'Adaugă', addchild: 'Adaugă subelement', archive: 'Arhivează', restore: 'Restaurează',
        check: 'Confirmă', close: 'Închide', down: 'Mută mai jos', up: 'Mută mai sus', download: 'Descarcă', load: 'Descarcă',
        drag: 'Mută prin tragere', exit: 'Ieșire', export: 'Exportă', files: 'Fișiere', help: 'Ajutor', history: 'Istoric',
        link: 'Preia în stoc', lock: 'Blochează', unlock: 'Deblochează', move: 'Mută', nas: 'NAS', params: 'Parametri',
        print: 'Tipărește', project: 'Adaugă proiect', pull: 'Preia', reactivate: 'Reactivează', readers: 'Cititori',
        receipt: 'Bon', reduce: 'Reduce', renew: 'Reînnoiește', reserve: 'Rezervă', return: 'Returnează', risk: 'Adaugă analiză de risc',
        undo: 'Anulează', upload: 'Încarcă', value: 'Valoare', view: 'Vizualizează', void: 'Stornează'
    };
    const taken = { yes: 'Preluată', partial: 'Preluată parțial', maybe: 'Posibil preluată', no: 'Nepreluată' };

    function tableAfter(host) {
        if (host.dataset.scope === 'list') { const next = host.nextElementSibling; return next && !next.classList.contains('icon-legend-host') ? next : null; }
        for (let el = host.nextElementSibling; el; el = el.nextElementSibling) {
            if (el.classList.contains('icon-legend-host')) return null;
            if (el.tagName === 'TABLE') return el;
            const inner = el.querySelector('table');
            if (inner) return inner;
        }
        return null;
    }

    function overrides(host) {
        const map = {};
        (host.dataset.labels || '').split('|').forEach(function (part) {
            const i = part.indexOf('=');
            if (i > 0) map[part.slice(0, i)] = part.slice(i + 1);
        });
        return map;
    }

    function items(host, table) {
        const over = overrides(host), found = [], seen = new Set();
        function add(kind, name, text) { const key = kind + ':' + text; if (!seen.has(key)) { seen.add(key); found.push({ kind: kind, name: name, text: text }); } }
        const used = { row: new Set(), taken: new Set() };
        table.querySelectorAll('.row-icon, .taken-icon').forEach(function (el) {
            const set = el.classList.contains('row-icon') ? used.row : used.taken;
            el.classList.forEach(function (c) { if (c in (set === used.row ? labels : taken)) set.add(c); });
        });
        Object.keys(labels).forEach(function (name) { if (used.row.has(name)) add('row-icon', name, over[name] || labels[name]); });
        Object.keys(taken).forEach(function (name) { if (used.taken.has(name)) add('taken-icon', name, over[name] || taken[name]); });
        return found;
    }

    function fill(host) {
        const table = host.dataset.hidden === 'true' ? null : tableAfter(host);
        const list = table ? items(host, table) : [];
        const note = host.dataset.note || '';
        const signature = list.map(function (i) { return i.kind + '.' + i.name + '=' + i.text; }).join('|') + '#' + note;
        if (host.dataset.signature === signature) return;
        host.dataset.signature = signature;
        host.textContent = '';
        if (list.length === 0) { host.hidden = true; return; }
        host.hidden = false;
        const wrap = document.createElement('div'); wrap.className = 'icon-legend'; wrap.setAttribute('role', 'group');
        const title = document.createElement('p'); title.className = 'icon-legend-title'; title.textContent = 'Legenda iconițe';
        const box = document.createElement('div'); box.className = 'icon-legend-box';
        list.forEach(function (i) {
            const item = document.createElement('span'); item.className = 'icon-legend-item';
            const icon = document.createElement('span'); icon.setAttribute('aria-hidden', 'true');
            icon.className = i.kind === 'row-icon' ? 'row-icon ' + i.name + ' legend-icon' : 'taken-icon ' + i.name;
            item.appendChild(icon); item.appendChild(document.createTextNode(i.text)); box.appendChild(item);
        });
        if (note) { const n = document.createElement('span'); n.className = 'icon-legend-item'; const s = document.createElement('small'); s.textContent = note; n.appendChild(s); box.appendChild(n); }
        wrap.appendChild(title); wrap.appendChild(box); host.appendChild(wrap);
    }

    let queued = false;
    function refresh() { queued = false; document.querySelectorAll('.icon-legend-host').forEach(fill); }
    function schedule() { if (!queued) { queued = true; requestAnimationFrame(refresh); } }

    new MutationObserver(schedule).observe(document.documentElement, { childList: true, subtree: true });
    document.addEventListener('DOMContentLoaded', schedule);
    window.blazorIconLegend = { refresh: schedule };
})();
