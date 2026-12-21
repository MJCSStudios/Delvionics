'use strict';
// All edits apply to a detached draft. The live layout changes only after a successful save.
function createEditor() {
    const $ = <S extends string>(s: S) => document.querySelector(s) as DeckElement<S>,
        clone = structuredClone;
    let api: EditorCallbacks;
    let draft: DeckLayout | null = null;
    let at: number,
        index: number,
        library: boolean,
        kind: string,
        history: [DeckLayout, number, number][],
        opened: boolean,
        drag: TileDrag | null = null;
    let epoch = 0,
        busy = false;
    const page = () => draft!.pages[at],
        tiles = () => page().tiles,
        current = () => tiles()[index];
    const panel = () => $('.ed-panel'),
        dialog = () => $('dialog');

    const colors = ['#54e3da', '#62baff', '#bc9aff', '#ffb354', '#ff808a'];
    function node<K extends keyof HTMLElementTagNameMap>(
        tag: K,
        cls = '',
        ...children: (Node | string)[]
    ): HTMLElementTagNameMap[K] {
        const el = document.createElement(tag);
        el.className = cls;
        el.append(...children);
        return el;
    }
    const row = (...children: (Node | string)[]) => node('div', 'ed-row', ...children);
    const label = (text: string) => node('label', 'ed-label', text);
    function svg(key: string) {
        const el = node('span');
        el.innerHTML = api.icon(key);
        return el.firstElementChild || el;
    }
    function btn(text: Node | string, run: (event: MouseEvent) => unknown, cls = '', id = '', disabled = false) {
        const b = node('button', 'ed-btn ' + cls, text);
        b.type = 'button';
        b.onclick = run;
        b.disabled = disabled;
        if (id) b.id = id;
        return b;
    }
    function field(value: string, length: number, title: string) {
        const el = node('input', 'ed-field');
        el.value = value;
        el.maxLength = length;
        el.setAttribute('aria-label', title);
        return el;
    }
    function note(text = '') {
        const el = node('div', 'ed-note', text);
        el.setAttribute('role', 'status');
        return el;
    }
    function report(text: string) {
        $('.ed-note').textContent = text;
        $('.ed-note').scrollIntoView({ block: 'nearest' });
    }
    function log() {
        history.push([clone(draft!), at, index]);
        if (history.length > 40) history.shift();
        $('#ed-undo').disabled = false;
    }
    function undo() {
        if (history.length) {
            [draft, at, index] = history.pop()!;
            library = !current();
            opened = false;
            render();
        }
    }
    function change(fn: () => unknown) {
        log();
        fn();
        render();
    }
    function go(i: number) {
        at = i;
        index = 0;
        library = !current();
        opened = false;
        render();
        scrollTo(0, 0);
    }
    function choose(i: number) {
        index = i;
        library = false;
        opened = true;
        drawPanel();
    }
    function add(t: DeckTile) {
        if (tiles().length >= 48) {
            opened = false;
            drawPanel();
            report('Remove a tile before adding another. Maximum 48 per screen.');
            return;
        }
        change(() => {
            tiles().push(clone(t));
            index = tiles().length - 1;
            library = false;
            opened = true;
        });
        $('.ed-picked')?.scrollIntoView({ block: 'nearest' });
    }
    function move(from: number, to: number) {
        if (from === to || to < 0 || to >= tiles().length) return;
        change(() => {
            tiles().splice(to, 0, ...tiles().splice(from, 1));
            index = to;
            library = false;
        });
    }
    async function save() {
        if (busy) return;
        busy = true;
        const version = epoch;
        const main = $('main'),
            nav = $('nav'),
            header = $('header');
        for (const area of [main, nav, header]) area.inert = true;
        $('#ed-save').textContent = 'Saving…';
        try {
            await api.save(clone(draft!), at);
        } catch (e) {
            if (version === epoch)
                report(
                    e !== null && typeof e === 'object' && 'message' in e && typeof e.message === 'string'
                        ? e.message
                        : 'Could not save. Your draft is still open.',
                );
        } finally {
            if (version === epoch) {
                busy = false;
                for (const area of [main, nav, header]) area.inert = false;
                $('#ed-save').textContent = 'Save';
            }
        }
    }
    function render() {
        const focused = window.deckAccessibility?.capture();
        const controls = row(
            node('small', '', 'Edit mode'),
            btn('↶', undo, 'subtle', 'ed-undo', !history.length),
            btn('Cancel', () => api.cancel(), 'subtle', 'ed-cancel'),
            btn('Save', save, 'primary', 'ed-save'),
        );
        controls.classList.add('ed-tools');
        controls.querySelector<HTMLElement>('#ed-undo')!.setAttribute('aria-label', 'Undo');
        $('.ed-tools')?.remove();
        $('header>div').append(controls);
        const title = row(
            node('h1', 'ed-fill', page().name),
            btn('Screens', screens, 'subtle', 'ed-screens'),
            btn(
                '+ Add',
                () => {
                    opened = library = true;
                    drawPanel();
                },
                '',
                'ed-add',
            ),
        );
        title.classList.add('ed-title');
        const grid = node('div', 'ed-grid');
        window.deckWidgets.alignFlight(grid, tiles());
        const body = node(
            'div',
            'ed-body',
            node(
                'div',
                '',
                grid,
                node(
                    'p',
                    'ed-help',
                    'Drag the dotted handles to reorder or tap a tile to edit. Game actions are disabled.',
                ),
            ),
            node('aside', 'ed-panel'),
        );
        $('main').replaceChildren(title, note(), body);
        tiles().forEach((t, i) => {
            const b = window.deckWidgets.create(t, true);
            b.dataset.pos = String(i);
            b.append(node('span', 'ed-handle'));
            b.onpointerdown = (e) => begin(e, b, i);
            b.onclick = (e) => {
                e.preventDefault();
                e.stopPropagation();
                if (!drag) choose(i);
            };
            grid.append(b);
        });
        if (tiles().length < 48)
            grid.append(
                btn(
                    '+ Add tile',
                    () => {
                        library = opened = true;
                        drawPanel();
                    },
                    'ed-empty',
                ),
            );
        const nav = $('nav div');
        nav.replaceChildren(
            ...draft!.pages.map((p, i) => {
                const b = node('button', at === i ? 'active' : '', svg(p.icon), node('span', '', p.name));
                b.setAttribute('aria-current', at === i ? 'page' : 'false');
                b.onclick = () => go(i);
                return b;
            }),
        );
        if (draft!.pages.length < 10) {
            const b = node('button', '', node('span', '', '＋'), node('span', '', 'New'));
            b.onclick = () => screenForm();
            nav.append(b);
        }
        const active = nav.querySelector<HTMLElement>('.active')!;
        nav.scrollLeft = active.offsetLeft - (nav.clientWidth - active.clientWidth) / 2;
        refresh(api.snapshot());
        drawPanel();
        window.deckAccessibility?.restore(focused);
    }
    function refresh(snapshot: DeckState) {
        if (!draft) return;
        $('.ed-grid')
            ?.querySelectorAll<HTMLButtonElement>('[data-pos]')
            .forEach((b) => window.deckWidgets.update(b, tiles()[Number(b.dataset.pos)], snapshot, true));
    }
    function drawPanel() {
        const focused = window.deckAccessibility?.capture(panel());
        const p = panel();
        $('.ed-shade')?.remove();
        const close = () => {
            opened = false;
            drawPanel();
        };
        if (opened) {
            const shade = node('div', 'ed-shade');
            shade.onclick = close;
            p.before(shade);
        }
        p.classList.toggle('open', opened);
        p.scrollTop = 0;
        document
            .querySelectorAll<HTMLButtonElement>('.ed-grid [data-pos]')
            .forEach((b) => b.classList.toggle('ed-picked', !library && Number(b.dataset.pos) === index));
        const mobileHead = row(
            node('h2', 'ed-fill', library ? 'Add a tile' : 'Edit tile'),
            btn('Done', close, 'subtle'),
        );
        mobileHead.classList.add('ed-mobile');
        const tabs = row(
            ...['Edit tile', '＋ Add tile'].map((text, i) =>
                btn(
                    text,
                    () => {
                        library = !!i;
                        drawPanel();
                    },
                    library === !!i ? 'chosen' : '',
                    '',
                    !i && !current(),
                ),
            ),
        );
        tabs.classList.add('ed-seg', 'ed-desktop');
        p.replaceChildren(mobileHead, tabs);
        if (library || !current()) showLibrary(p);
        else properties(p, current());
        window.deckAccessibility?.choices(p);
        window.deckAccessibility?.sheet(p, opened);
        window.deckAccessibility?.restore(focused, p);
    }
    function showLibrary(p: HTMLElement) {
        const tabs = row(
            ...['action', 'widget'].map((k) =>
                btn(
                    k === 'action' ? 'Buttons' : 'Widgets',
                    () => {
                        kind = k;
                        drawPanel();
                    },
                    k === kind ? 'chosen' : '',
                ),
            ),
        );
        tabs.classList.add('ed-seg');
        const search = field('', 100, 'Search tiles');
        search.type = 'search';
        search.placeholder = 'Search ' + (kind === 'action' ? 'buttons' : 'widgets') + '…';
        search.id = 'ed-search';
        const list = node('div', 'ed-items');
        const catalog = window.deckWidgets.catalog(api.snapshot()).filter((t) => t.kind === kind);
        const filter = () => {
            const q = search.value.trim().toLowerCase();
            const matches = catalog.filter((t) => (t.label + ' ' + t.key).toLowerCase().includes(q));
            list.replaceChildren(
                ...matches.map((t) => {
                    const b = btn(t.label, () => add(t));
                    b.prepend(svg(t.icon));
                    b.title = t.key;
                    return b;
                }),
            );
            if (!matches.length)
                list.append(
                    node(
                        'p',
                        '',
                        catalog.length ? 'No matches' : 'No tiles available. Connect to the game for more actions.',
                    ),
                );
        };
        search.oninput = filter;
        filter();
        p.append(
            node('h2', 'ed-desktop', 'Tile library'),
            node('p', '', page().name + ' · ' + tiles().length + ' / 48 tiles'),
            tabs,
            search,
            list,
        );
    }
    function properties(p: HTMLElement, t: DeckTile) {
        const group = t.kind === 'widget' && t.key === 'status';
        p.append(
            node('h2', 'ed-row', svg(t.icon), t.label),
            node('p', '', t.kind === 'action' ? 'Action · ' + t.key : 'Telemetry · ' + t.key),
        );
        const input = field(t.label, 32, 'Display label');
        input.id = 'ed-label';
        let started = false;
        input.oninput = () => {
            if (!started) {
                log();
                started = true;
            }
            if (input.value.trim()) {
                t.label = input.value.trim();
                const b = $('.ed-picked');
                const replacement = window.deckWidgets.create(t, true);
                replacement.dataset.pos = String(index);
                replacement.onpointerdown = (e) => begin(e, replacement, index);
                const n = index;
                replacement.onclick = () => choose(n);
                replacement.append(node('span', 'ed-handle'));
                b.replaceWith(replacement);
                replacement.classList.add('ed-picked');
                refresh(api.snapshot());
            }
        };
        input.onblur = () => {
            input.value = t.label;
            started = false;
        };
        p.append(label('Display label'), input);
        p.append(
            label('Tile height'),
            row(
                ...(
                    [
                        [1, 'Full'],
                        [0.5, 'Half'],
                    ] satisfies [number, string][]
                ).map(([height, title]) => {
                    const b = btn(
                        title,
                        () => change(() => (t.height = height)),
                        (t.height ?? 1) === height ? 'chosen' : '',
                    );
                    b.setAttribute('aria-pressed', String((t.height ?? 1) === height));
                    return b;
                }),
            ),
        );
        if (!group) {
            p.append(
                label('Tile width'),
                row(
                    ...[1, 2, 3].map((w) =>
                        btn(w + ' wide', () => change(() => (t.width = w)), t.width === w ? 'chosen' : ''),
                    ),
                ),
            );
            p.append(
                label('Accent'),
                row(
                    ...colors.map((c, i) => {
                        const sw = node('i', 'ed-swatch');
                        sw.style.setProperty('--ink', c);
                        const b = btn(sw, () => change(() => (t.color = i)), t.color === i ? 'chosen' : '');
                        b.setAttribute('aria-label', ['Teal', 'Blue', 'Purple', 'Amber', 'Coral'][i]);
                        return b;
                    }),
                ),
            );
        }
        if (t.kind === 'action')
            p.append(
                label('Button icon'),
                iconPicker(t.icon, (key) => change(() => (t.icon = key))),
            );
        p.append(
            label('Position · ' + (index + 1) + ' of ' + tiles().length),
            row(
                btn('‹ Earlier', () => move(index, index - 1), '', '', index === 0),
                btn('Later ›', () => move(index, index + 1), '', '', index === tiles().length - 1),
            ),
            node('hr'),
            row(
                btn('Copy', () => add(t), 'subtle', '', tiles().length >= 48),
                btn(
                    'Remove',
                    () =>
                        change(() => {
                            tiles().splice(index, 1);
                            index = Math.max(0, index - 1);
                            opened = false;
                            library = !current();
                        }),
                    'subtle danger',
                ),
            ),
        );
    }
    function iconPicker(selected: string, onchange: (key: string) => void) {
        const group = node('div', 'ed-picker');
        for (const key of api.icons) {
            const b = btn(
                svg(key),
                () => {
                    group.querySelector<HTMLElement>('.chosen')?.classList.remove('chosen');
                    b.classList.add('chosen');
                    window.deckAccessibility?.choices(group);
                    onchange(key);
                },
                selected === key ? 'chosen' : '',
            );
            b.setAttribute('aria-label', key);
            group.append(b);
        }
        return group;
    }

    function modal(title: string, ...children: (Node | string)[]) {
        const d = dialog();
        window.deckAccessibility?.beginDialog(d);
        d.classList.add('ed-modal');
        d.replaceChildren(
            row(
                node('h2', 'ed-fill', title),
                btn('Done', () => d.close(), 'subtle'),
            ),
            ...children,
        );
        window.deckAccessibility.openDialog(d);
    }
    function screens() {
        const d = dialog(),
            status = note();
        function reorder(i: number, j: number) {
            const selected = page();
            change(() => {
                draft!.pages.splice(j, 0, ...draft!.pages.splice(i, 1));
                at = draft!.pages.indexOf(selected);
            });
            screens();
        }
        const rows = draft!.pages.map((p, i) => {
            const b = btn(p.name, () => screenForm(i), 'ed-fill subtle');
            b.prepend(svg(p.icon));
            const prev = btn('‹', () => reorder(i, i - 1), 'subtle', '', !i);
            const next = btn('›', () => reorder(i, i + 1), 'subtle', '', i === draft!.pages.length - 1);
            prev.setAttribute('aria-label', 'Move earlier');
            next.setAttribute('aria-label', 'Move later');
            const r = row(
                b,
                prev,
                next,
                btn('Copy', () => screenForm(-1, i), 'subtle', '', draft!.pages.length >= 10),
            );
            r.classList.add('ed-list');
            return r;
        });
        const file = node('input');
        file.type = 'file';
        file.accept = '.json,application/json';
        file.hidden = true;
        file.id = 'ed-import';
        file.style.display = 'none';
        file.onchange = async () => {
            const version = epoch;
            if (!file.files!.length) return;
            try {
                const incoming = await api.importFile(file.files![0]);
                if (version !== epoch || !file.isConnected || !d.open) return;
                modal(
                    'Import layout?',
                    node('p', '', incoming.pages.map((p) => p.name).join(' · ')),
                    node('p', '', 'This replaces the draft. Review imported buttons before saving.'),
                    btn(
                        'Import ' + incoming.pages.length + ' screens',
                        () => {
                            log();
                            draft = clone(incoming);
                            d.close();
                            go(0);
                        },
                        'full primary ed-full',
                    ),
                );
            } catch (e) {
                status.textContent =
                    e !== null && typeof e === 'object' && 'message' in e && typeof e.message === 'string'
                        ? e.message
                        : 'Invalid file.';
            } finally {
                file.value = '';
            }
        };
        modal(
            'Manage screens',
            node('p', '', 'Tap a name to edit it. Use the arrows to change tab order.'),
            ...rows,
            node('p', '', draft!.pages.length + ' of 10 screens'),
            btn('+ New screen', () => screenForm(), 'primary ed-full', '', draft!.pages.length >= 10),
            node('hr'),
            row(
                btn('Import JSON', () => file.click(), 'ed-fill'),
                btn(
                    'Export JSON',
                    () => {
                        try {
                            api.exportFile(clone(draft!));
                        } catch (e) {
                            status.textContent =
                                e !== null && typeof e === 'object' && 'message' in e && typeof e.message === 'string'
                                    ? e.message
                                    : 'Could not read layout.';
                        }
                    },
                    'ed-fill',
                    'ed-export',
                ),
            ),
            file,
            status,
            btn(
                'Restore default screens',
                () =>
                    modal(
                        'Restore defaults?',
                        node('p', '', 'This replaces all screens in the draft. You can undo before saving.'),
                        btn(
                            'Restore defaults',
                            () => {
                                log();
                                draft = clone(api.defaults());
                                d.close();
                                go(0);
                            },
                            'ed-full danger',
                        ),
                    ),
                'ed-full subtle',
            ),
        );
    }
    function screenForm(i = -1, copy = -1) {
        const d = dialog(),
            p = draft!.pages[i],
            source = draft!.pages[copy];
        const name = field(p?.name || (source ? source.name.slice(0, 15) + ' copy' : ''), 20, 'Screen name');

        name.placeholder = 'e.g. Landing';
        const templates = api.templates(),
            items = [null, ...templates, ...draft!.pages];
        const select = node('select', 'ed-field');
        items.forEach((s, j) =>
            select.append(
                new Option(
                    !s ? 'Blank screen' : (j <= templates.length ? 'Starter · ' : 'Copy · ') + s.name,
                    String(j),
                ),
            ),
        );
        if (source) select.value = String(items.indexOf(source));
        let symbol = p?.icon || source?.icon || 'star';
        let picker = iconPicker(symbol, (k) => (symbol = k));
        select.onchange = () => {
            const selected = items[+select.value];
            name.value = selected?.name || '';
            symbol = selected?.icon || 'star';
            const next = iconPicker(symbol, (k) => (symbol = k));
            picker.replaceWith(next);
            picker = next;
        };
        const error = note();
        const apply = btn(
            p ? 'Apply' : 'Create screen',
            () => {
                const value = name.value.trim();
                if (!value) {
                    error.textContent = 'Enter a screen name.';
                    return;
                }
                log();
                if (p) {
                    p.name = value;
                    p.icon = symbol;
                } else
                    draft!.pages.push({ name: value, icon: symbol, tiles: clone(items[+select.value]?.tiles || []) });
                d.close();
                go(p ? i : draft!.pages.length - 1);
            },
            'primary ed-full',
        );
        modal(
            p ? 'Screen settings' : 'New screen',
            ...(!p ? [label('Start with'), select] : []),
            label('Screen name'),
            name,
            label('Icon'),
            picker,
            error,
            apply,
        );
        if (p) {
            const base =
                api.defaults().pages.find((t) => t.name === p.name) || templates.find((t) => t.name === p.name);
            if (base)
                d.append(
                    btn(
                        'Reset this screen',
                        () => {
                            log();
                            draft!.pages[i] = clone(base);
                            d.close();
                            go(i);
                        },
                        'ed-full subtle',
                    ),
                );
            if (draft!.pages.length > 1)
                d.append(
                    btn(
                        'Remove screen',
                        () => {
                            log();
                            draft!.pages.splice(i, 1);
                            d.close();
                            go(Math.min(i, draft!.pages.length - 1));
                        },
                        'ed-full subtle danger',
                    ),
                );
        }
    }
    // Pointer capture keeps the drop active across gaps. Only handles capture touch scrolling.
    function begin(e: PointerEvent, b: HTMLButtonElement, i: number) {
        if (drag || e.button !== 0 || (e.pointerType === 'touch' && !(e.target as Element).closest('.ed-handle')))
            return;
        const d: TileDrag = (drag = {
            id: e.pointerId,
            i,
            b,
            x: e.clientX,
            y: e.clientY,
            r: b.getBoundingClientRect(),
        });
        b.setPointerCapture(d.id);
        b.onpointermove = (moveEvent) => {
            if (drag !== d || moveEvent.pointerId !== d.id) return;
            const { clientX: x, clientY: y } = moveEvent;
            if (!d.ghost && Math.hypot(x - d.x, y - d.y) < 7) return;
            if (!d.ghost) {
                d.ghost = b.cloneNode(true) as HTMLButtonElement;
                d.ghost.classList.add('ed-ghost');
                d.ghost.removeAttribute('data-pos');
                d.ghost.inert = true;
                document.body.append(d.ghost);
                b.classList.add('ed-moving');
            }
            Object.assign(d.ghost.style, {
                width: d.r.width + 'px',
                height: d.r.height + 'px',
                left: x - d.x + d.r.left + 'px',
                top: y - d.y + d.r.top + 'px',
            });
            if (y < 90) scrollBy(0, -18);
            else if (y > innerHeight - 96) scrollBy(0, 18);
            d.dest?.classList.remove('ed-target');
            d.dest = document.elementFromPoint(x, y)?.closest('.ed-grid [data-pos]');
            if (d.dest !== b) d.dest?.classList.add('ed-target');
        };
        b.onpointerup = (event) => {
            if (drag !== d || event.pointerId !== d.id) return;
            clearDrag();
            if (d.ghost) {
                b.addEventListener('click', suppress, { capture: true, once: true });
                setTimeout(() => b.removeEventListener('click', suppress, true), 120);
                if (d.dest) move(i, Number(d.dest.dataset.pos));
            }
        };
        b.onpointercancel = b.onlostpointercapture = () => {
            if (drag === d) clearDrag();
        };
    }
    function suppress(e: Event) {
        e.stopImmediatePropagation();
        e.preventDefault();
    }
    function clearDrag() {
        drag?.ghost?.remove();
        drag?.dest?.classList.remove('ed-target');
        drag?.b.classList.remove('ed-moving');
        drag = null;
    }
    function escape(e: KeyboardEvent) {
        if (e.key === 'Escape' && !dialog().open && opened) {
            opened = false;
            drawPanel();
        }
    }
    function start(layout: DeckLayout, pageIndex: number, callbacks: EditorCallbacks) {
        stop();
        api = callbacks;
        draft = clone(layout);
        kind = 'action';
        history = [];
        document.body.classList.add('ed-editing');
        document.addEventListener('keydown', escape);
        go(Math.max(0, Math.min(pageIndex, draft!.pages.length - 1)));
    }
    function stop() {
        if (!draft) return;
        epoch++;
        clearDrag();
        busy = false;
        window.deckAccessibility?.sheet(panel(), false);
        draft = null;
        document.body.classList.remove('ed-editing');
        document.removeEventListener('keydown', escape);
        $('.ed-tools')?.remove();
        for (const el of [$('main'), $('nav'), $('header')]) el.inert = false;
        const d = dialog();
        if (d.classList.contains('ed-modal')) {
            d.close();
            d.classList.remove('ed-modal');
            d.replaceChildren();
        }
    }
    return { start, refresh, stop };
}
window.deckEditor = createEditor();