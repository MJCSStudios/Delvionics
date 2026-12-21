'use strict';
// Only the layout schema crosses the export boundary. Never include credentials, device IDs,
// live readings or revision numbers in a file meant for another device.
function createLayouts() {
    const $ = <S extends string>(selector: S) => document.querySelector(selector) as DeckElement<S>;
    const widgets = window.deckWidgets;
    const editor = window.deckEditor;
    let ui: LayoutUi,
        catalog: Set<string>,
        current: DeckLayout | null = null,
        revision = 0,
        index = 0;
    let editing = false,
        switching = false,
        ready = false,
        generation = 0,
        mounted: { button: HTMLButtonElement; tile: DeckTile }[] = [];
    const editButton = $('#layout-edit');

    function requireFields(value: unknown, keys: string[], where: string): asserts value is Record<string, unknown> {
        if (
            !value ||
            typeof value !== 'object' ||
            Array.isArray(value) ||
            Object.keys(value).length !== keys.length ||
            !keys.every((k) => Object.hasOwn(value, k))
        )
            throw Error('Unexpected fields in ' + where + '. Choose a Delvionics layout file.');
    }

    function name(value: unknown, length: number): value is string {
        return (
            typeof value === 'string' &&
            value.trim().length > 0 &&
            value.length <= length &&
            !/[\u0000-\u001f\u007f-\u009f]/.test(value)
        );
    }

    function validate(layout: unknown): DeckLayout {
        requireFields(layout, ['version', 'pages'], 'layout');
        if (layout.version !== 1) throw Error('Unsupported layout version. Expected version 1.');
        if (!Array.isArray(layout.pages) || !layout.pages.length || layout.pages.length > 10)
            throw Error('A layout must have 1 to 10 screens.');
        layout.pages.forEach((page, i) => {
            const where = 'screen ' + (i + 1);
            requireFields(page, ['name', 'icon', 'tiles'], where);
            if (!name(page.name, 20) || typeof page.icon !== 'string' || !ui.icons.includes(page.icon))
                throw Error('Check the name and icon on ' + where + '.');
            if (!Array.isArray(page.tiles) || page.tiles.length > 48)
                throw Error('Each screen can contain up to 48 tiles.');
            page.tiles.forEach((tile, j) => {
                const pos = where + ', tile ' + (j + 1);
                requireFields(
                    tile,
                    [
                        'kind',
                        'key',
                        'label',
                        'icon',
                        'width',
                        'color',
                        ...(tile != null && Object.hasOwn(tile, 'height') ? ['height'] : []),
                    ],
                    pos,
                );
                if (
                    Object.hasOwn(tile, 'height') &&
                    (typeof tile.height !== 'number' || ![0.5, 1].includes(tile.height))
                )
                    throw Error('Invalid tile height on ' + pos + '.');
                if (
                    !name(tile.label, 32) ||
                    typeof tile.icon !== 'string' ||
                    !ui.icons.includes(tile.icon) ||
                    typeof tile.width !== 'number' ||
                    ![1, 2, 3].includes(tile.width) ||
                    typeof tile.color !== 'number' ||
                    ![0, 1, 2, 3, 4].includes(tile.color)
                )
                    throw Error('Invalid tile settings on ' + pos + '.');
                if (tile.kind === 'widget') {
                    if (
                        typeof tile.key !== 'string' ||
                        !catalog.has(tile.key) ||
                        (tile.key === 'status' && tile.width !== 3)
                    )
                        throw Error('Unsupported widget on ' + pos + '.');
                } else if (
                    tile.kind !== 'action' ||
                    typeof tile.key !== 'string' ||
                    !/^[a-zA-Z0-9_.:-]{1,128}$/.test(tile.key)
                ) {
                    throw Error('Invalid action on ' + pos + '.');
                }
            });
        });
        return layout as unknown as DeckLayout;
    }

    async function importFile(file: File | undefined) {
        if (!file || file.size > 262144) throw Error('Choose a layout JSON file up to 256 KiB.');
        let input: unknown;
        try {
            input = JSON.parse(await file.text());
        } catch {
            throw Error('Could not read this JSON file. The current draft is unchanged.');
        }
        return validate(input);
    }

    function exportFile(layout: DeckLayout) {
        const blob = new Blob([JSON.stringify(validate(layout))], { type: 'application/json' });
        if (blob.size > 262144) throw Error('This layout exceeds the file size limit.');
        const link = document.createElement('a');
        link.download = 'Delvionics-' + new Date().toISOString().slice(0, 10) + '.json';
        link.href = URL.createObjectURL(blob);
        document.body.append(link);
        link.click();
        link.remove();
        setTimeout(() => URL.revokeObjectURL(link.href), 60000);
    }

    async function request(body?: { revision: number; layout: DeckLayout }) {
        return fetch('/layout', {
            method: body ? 'POST' : 'GET',
            credentials: 'same-origin',
            mode: 'same-origin',
            headers: { 'X-Delvionics': '1', 'Content-Type': 'application/json' },
            redirect: 'error',
            cache: 'no-store',
            signal: AbortSignal.timeout(8000),
            body: body ? JSON.stringify(body) : undefined,
        });
    }

    function setLayout(data: LayoutResponse) {
        if (!Number.isSafeInteger(data.revision) || data.revision < 0) throw Error('Unexpected layout revision.');
        current = data.layout === null ? null : validate(data.layout);
        revision = data.revision;
        ready = true;
        window.deckFlightTools?.layoutChanged();
    }

    // Load after the stream authenticates. Never overwrite a draft on tab resume.
    async function load(remembered: boolean) {
        if (editing) return;
        editButton.hidden = false;
        if (!remembered) return;
        const id = ++generation;
        editButton.disabled = true;
        try {
            const response = await request();
            if (id !== generation || editing) return;
            if (!response.ok) throw Error();
            const data = await response.json();
            if (id !== generation || editing) return;
            if (!ready || data.revision !== revision) {
                setLayout(data);
                if (current) index = Math.min(index, current.pages.length - 1);
                ui.render();
            }
        } catch {
            if (id === generation) {
                ready = false;
                ui.toast('Layout unavailable. Reconnect to the PC or tap Edit to retry.');
            }
        } finally {
            if (id === generation) editButton.disabled = false;
        }
    }

    function exit() {
        if (editing) editor.stop();
        editing = false;
        ui.render();
        window.deckFlightTools?.refresh();
        window.scrollTo(0, 0);
    }

    function reset() {
        generation++;
        ready = false;
        editButton.hidden = true;
        editButton.disabled = false;
        current = null;
        revision = index = 0;
        mounted = [];
        exit();
        window.deckFlightTools?.layoutChanged();
    }

    async function save(layout: DeckLayout, active: number) {
        if (!editing || !ready || !paired) throw Error('Reconnect to the companion before saving.');
        const id = generation;
        const payload = { revision, layout: validate(layout) };
        let response;
        try {
            response = await request(payload);
        } catch {
            throw Error('Save not confirmed. Export your draft before reloading.');
        }
        if (id !== generation || !editing) return;
        if (response.status === 409)
            throw Error('Another tab saved changes. Export your draft, then reload before importing it.');
        if (response.status === 413) throw Error('Layout too large. Remove a few tiles and save again.');
        if (!response.ok) throw Error('Save failed. Your draft is still here. Check the PC connection.');
        const data = await response.json();
        if (id !== generation || !editing) return;
        setLayout(data);
        index = Math.min(active, current!.pages.length - 1);
        exit();
        ui.toast('Layout saved on the PC');
    }

    async function start() {
        if (editing || switching) return;
        if (!paired) return ui.toast('Connect to your PC to edit.');
        if (!ui.remembered()) return window.options('Select Remember this device to save layouts on the PC.');
        if (!ready) await load(true);
        if (!ready || editing || switching || !paired) return;
        const layout = structuredClone(current || widgets.defaults());
        editing = true;
        try {
            editor.start(layout, current ? index : Math.min(ui.page(), layout.pages.length - 1), {
                save,
                cancel: exit,
                importFile,
                exportFile,
                defaults: widgets.defaults,
                templates: widgets.templates,
                icon: ui.icon,
                icons: ui.icons,
                snapshot: ui.snapshot,
            });
            window.deckFlightTools?.refresh();
        } catch (error) {
            exit();
            ui.toast('Editor unavailable. Reload the dashboard.');
            console.error(error);
        }
    }

    // Profiles use the same revision check as the editor; a switch never overwrites another tab's work.
    async function applyProfile(layout: DeckLayout) {
        if (editing || switching || !ready || !paired || !ui.remembered())
            throw Error('Connect and remember this browser, then finish editing before switching profiles.');
        const id = generation;
        switching = true;
        try {
            const response = await request({ revision, layout: validate(structuredClone(layout)) });
            if (response.status === 409)
                throw Error('Another tab changed the layout. Reload before switching profiles.');
            if (!response.ok) throw Error('Profile switch failed. Check the PC connection.');
            const data = await response.json();
            if (id !== generation) throw Error('Connection changed. Reconnect before switching profiles.');
            setLayout(data);
            index = 0;
            ui.render();
        } finally {
            switching = false;
        }
    }

    // Use textContent for all labels from the paired device, including imported JSON.
    function mount() {
        document.body.classList.toggle('saved-layout', !!current);
        if (!current) return false;
        const page = current.pages[index];
        $('main').innerHTML =
            '<div class="row title"><h1></h1><span class="ship push"></span></div><div class="dw-grid"></div>';
        $('main h1').textContent = page.name;
        $('.ship').innerHTML = ui.icon('flight') + ' <span id="ship"></span>';
        const grid = $('.dw-grid');
        widgets.alignFlight(grid, page.tiles);
        mounted = page.tiles.map((tile) => {
            const button = widgets.create(tile, false);
            button.onclick = (event) => {
                if (!editing && !button.disabled && button.isConnected) widgets.activate(tile, event);
            };
            grid.append(button);
            return { button, tile };
        });
        if (!mounted.length) {
            const empty = document.createElement('button');
            empty.className = 'mode empty-layout';
            empty.textContent = '+ Add your first widget or button';
            empty.onclick = start;
            grid.append(empty);
        }
        const nav = $('nav div');
        nav.replaceChildren();
        current.pages.forEach((screen, i) => {
            const button = document.createElement('button');
            button.innerHTML = ui.icon(screen.icon);
            const label = document.createElement('span');
            label.textContent = screen.name;
            button.append(label);
            button.title = screen.name;
            if (i === index) {
                button.className = 'active';
                button.setAttribute('aria-current', 'page');
            }
            button.onclick = () => {
                index = i;
                ui.render();
                window.scrollTo(0, 0);
            };
            nav.append(button);
        });
        nav.children[index].scrollIntoView({ block: 'nearest', inline: 'nearest' });
        return true;
    }

    function refresh(snapshot: DeckState) {
        if (editing) editor.refresh(snapshot);
        else if (current) {
            for (const { button, tile } of mounted) widgets.update(button, tile, snapshot, false);
        } else return false;
        return true;
    }

    function init(api: LayoutUi) {
        ui = api;
        catalog = new Set(
            widgets
                .catalog({})
                .filter((t) => t.kind === 'widget')
                .map((t) => t.key),
        );
        editButton.onclick = start;
    }

    return {
        init,
        load,
        reset,
        mount,
        refresh,
        validate,
        applyProfile,
        capture: (): DeckLayout => structuredClone(current || widgets.defaults()),
        get hasSaved() {
            return !!current;
        },
        get editing() {
            return editing;
        },
    };
}
window.deckLayouts = createLayouts();