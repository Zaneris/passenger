// Every element a page shows, in document order, for ShownHtml: what it is, its place, its own words and what it cuts off.
// The page itself is only read; "marked" is its text with each tag's line on it, parsed apart from the page.
((marked, mark, most) => {
    const lines = new Map();
    const pair = (shown, written) => {
        const line = written.getAttribute(mark);
        if (line) {
            lines.set(shown, Number(line));
        }
        const left = [...written.children];
        let from = 0;
        for (const child of shown.children) {
            const at = left.findIndex((w, i) => i >= from && w.localName === child.localName && w.id === child.id);
            if (at >= 0) {
                from = at + 1;
                pair(child, left[at]);
            }
        }
    };
    pair(document.documentElement, new DOMParser().parseFromString(marked, 'text/html').documentElement);
    const box = r => ({ x: r.left + scrollX, y: r.top + scrollY, width: r.width, height: r.height });
    const parts = [];
    const walk = (element, holder) => {
        if (parts.length >= most || ['script', 'style', 'template', 'noscript', 'head'].includes(element.localName)) {
            return;
        }
        const style = getComputedStyle(element);
        if (style.display === 'none' || Number(style.opacity) === 0) {
            return;
        }
        let at = holder;
        const place = element.getBoundingClientRect();
        if (style.visibility === 'visible' && (place.width > 0 || place.height > 0)) {
            const own = [...element.childNodes].filter(n => n.nodeType === Node.TEXT_NODE && n.data.trim());
            const field = ['input', 'textarea', 'select'].includes(element.localName);
            const said = field ? (element.type === 'password' ? '' : element.localName === 'select' ? element.selectedOptions[0]?.text ?? '' : element.value || element.placeholder || '')
                : element.localName === 'img' ? element.alt : own.map(n => n.data.replace(/\s+/g, ' ').trim()).join(' ');
            let words = null;
            if (own.length) {
                const range = document.createRange();
                range.setStartBefore(own[0]);
                range.setEndAfter(own[own.length - 1]);
                words = box(range.getBoundingClientRect());
            } else if (field && said) {
                words = box(place);
            }
            const cuts = style.overflowX !== 'visible' || style.overflowY !== 'visible';
            const wide = own.length && style.overflowX === 'hidden' && element.scrollWidth > element.clientWidth + 1 ? element.scrollWidth : null;
            at = parts.length;
            parts.push({
                tag: element.localName, id: element.id, classes: [...element.classList].slice(0, 3).join('.'), line: lines.get(element) ?? null, holder,
                box: box(place), said, words, size: parseFloat(style.fontSize), bold: Number(style.fontWeight) >= 600, wide,
                clips: cuts, across: ['auto', 'scroll'].includes(style.overflowX), along: ['auto', 'scroll'].includes(style.overflowY),
                disabled: element.matches(':disabled'), used: own.length > 0 || field || ['a', 'button', 'img'].includes(element.localName),
                unread: element.localName === 'img' && element.complete && element.naturalWidth === 0 ? element.getAttribute('src') : null,
            });
        }
        for (const child of element.children) {
            walk(child, at);
        }
    };
    walk(document.documentElement, null);
    const root = document.documentElement;
    return JSON.stringify({ width: Math.max(root.clientWidth, root.scrollWidth), height: Math.max(root.clientHeight, root.scrollHeight), parts });
})
