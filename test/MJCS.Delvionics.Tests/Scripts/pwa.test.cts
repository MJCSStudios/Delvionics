'use strict';
// Unit tests for wwwroot/sw.js and the wake lock logic in wwwroot/app.js.
// Runs the shipped files in isolated Node VM contexts with small browser mocks. No network, game or npm package.
import assert = require('node:assert/strict');
import fs = require('node:fs');
import path = require('node:path');
import vm = require('node:vm');
import flightTests = require('./flight-tools.test.cjs');

const web = process.argv[2]!;
const ORIGIN = 'https://192.168.1.17:7443';
const tests: [string, () => unknown][] = [];
const test: TestRegister = (name, body) => tests.push([name, body]);
flightTests(test, web);
const tick = () => new Promise((resolve) => setImmediate(resolve));

test('every dashboard script compiles', () => {
    for (const file of [
        'accessibility.js',
        'app.js',
        'custom.js',
        'widgets.js',
        'editor.js',
        'layouts.js',
        'flight-tools.js',
        'render.js',
        'connection.js',
        'sw.js',
    ])
        new vm.Script(fs.readFileSync(path.join(web, file), 'utf8'), { filename: file });
});

test('saved-layout intoxication widget distinguishes unknown readings from sober', () => {
    // Exercise the shipped renderer with only the DOM operations needed by a data tile.
    class TileElement {
        textContent = '';
        style = { color: '', setProperty() {} };
        classList = { add() {}, toggle() {} };
        children = new Map<string, TileElement>();
        querySelector(selector: string): TileElement {
            if (!this.children.has(selector)) this.children.set(selector, new TileElement());
            return this.children.get(selector)!;
        }
    }
    const context = vm.createContext({ window: {}, document: { createElement: () => new TileElement() } });
    vm.runInContext(fs.readFileSync(path.join(web, 'widgets.js'), 'utf8'), context);
    const widgets = (context.window as Pick<Window, 'deckWidgets'>).deckWidgets;
    widgets.init({
        paths: {},
        icon: () => '',
        meters: [],
        keys: [],
        modes: [],
        vitals: [],
        readings: [],
        surroundings: [],
        instruments: [],
        powerGroups: [],
        panelLamps: [],
        lamps: [],
        gauge() {},
        showInstruments() {},
        available: () => false,
        format: (value) => String(value),
    });
    const tile = widgets.catalog().find((item) => item.key === 'intoxication')!;
    const button = widgets.create(tile, false);
    const cases: [DeckState['intoxication'], string][] = [
        [null, '—'],
        [undefined, '—'],
        [NaN, '—'],
        [Infinity, '—'],
        [-1, '—'],
        [4, '—'],
        [0.5, '—'],
        [0, 'Sober'],
        [1, 'Mildly intoxicated'],
        [2, 'Intoxicated'],
        [3, 'Overdosed'],
        [null, '—'],
    ];
    for (const [intoxication, expected] of cases) {
        widgets.update(button, tile, { connected: true, intoxication }, false);
        assert.equal(button.querySelector('b')!.textContent, expected, 'reading: ' + String(intoxication));
    }
});

test('layout validation rejects malformed tiles with their screen and tile location', () => {
    const context = vm.createContext({
        window: { deckWidgets: { catalog: () => [{ kind: 'widget', key: 'speed' }] }, deckEditor: {} },
        document: { querySelector: () => ({}) },
    });
    vm.runInContext(fs.readFileSync(path.join(web, 'layouts.js'), 'utf8'), context);
    const layouts = (context.window as Pick<Window, 'deckLayouts'>).deckLayouts;
    layouts.init({
        icon: () => '',
        icons: ['star'],
        snapshot: () => ({}),
        page: () => 0,
        remembered: () => false,
        render() {},
        toast() {},
    });
    const layout = (tile: unknown) => ({ version: 1, pages: [{ name: 'Flight', icon: 'star', tiles: [tile] }] });
    for (const malformed of [null, undefined, false, 0, 'tile', []]) {
        assert.throws(
            () => layouts.validate(layout(malformed)),
            /Unexpected fields in screen 1, tile 1\. Choose a Delvionics layout file\./,
        );
    }
    const tile = { kind: 'widget', key: 'speed', label: 'Speed', icon: 'star', width: 1, color: 0 };
    for (const candidate of [layout(tile), layout({ ...tile, height: 1 }), layout({ ...tile, height: 0.5 })])
        assert.equal(layouts.validate(candidate), candidate);
});

// ---------- Service worker ----------

function worker() {
    const handlers: Record<string, (event: WorkerTestEvent) => void> = {};
    const stores = new Map<string, Map<string, string>>();
    let offline = false;
    let storageFailure: 'open' | 'put' | null = null;
    let status = 200;
    const fetched: string[] = [];
    class LocalRequest extends Request {
        constructor(input: string | Request, init?: RequestInit) {
            super(typeof input === 'string' ? new URL(input, ORIGIN).href : input, init);
        }
    }
    const basic = (body: string, code: number) => {
        const response = new Response(body, { status: code });
        Object.defineProperty(response, 'type', { value: 'basic' });
        return response;
    };
    const fetchMock = async (request: string | Request) => {
        const url = new URL(typeof request === 'string' ? request : request.url, ORIGIN);
        fetched.push(url.pathname);
        if (offline) throw new TypeError('offline');
        return basic('live ' + url.pathname, status);
    };
    const open = async (name: string) => {
        if (storageFailure === 'open') throw Error('storage unavailable');
        if (!stores.has(name)) stores.set(name, new Map());
        const store = stores.get(name)!;
        const key = (request: string | Request) =>
            new URL(typeof request === 'string' ? request : request.url, ORIGIN).pathname;
        return {
            put: async (request: string | Request, response: Response) => {
                if (storageFailure === 'put') throw Error('quota exceeded');
                store.set(key(request), await response.text());
            },
            match: async (request: string | Request) =>
                store.has(key(request)) ? new Response(store.get(key(request))) : undefined,
            addAll: async (requests: Request[]) => {
                for (const request of requests) {
                    assert.equal(request.credentials, 'omit', 'precache must not send cookies');
                    store.set(key(request), await (await fetchMock(request)).text());
                }
            },
        };
    };
    const context: vm.Context = {
        self: {
            location: new URL(ORIGIN),
            addEventListener: (type: string, handler: (event: WorkerTestEvent) => void) => (handlers[type] = handler),
            skipWaiting: async () => {},
            clients: { claim: async () => {} },
        },
        caches: {
            open,
            keys: async () => [...stores.keys()],
            delete: async (name: string) => stores.delete(name),
        },
        fetch: fetchMock,
        Request: LocalRequest,
        Response,
        URL,
        AbortSignal,
        Promise,
        Set,
    };
    vm.createContext(context);
    vm.runInContext(fs.readFileSync(path.join(web, 'sw.js'), 'utf8'), context, { filename: 'sw.js' });
    const run = async (type: string, extra: { request?: Request } = {}) => {
        const waits: Promise<unknown>[] = [];
        const event: WorkerTestEvent = {
            ...extra,
            waitUntil: (p: Promise<unknown>) => {
                waits.push(p);
            },
            respondWith(p: Promise<Response>) {
                this.response = p;
            },
        };
        handlers[type](event);
        await Promise.all(waits);
        return event;
    };
    return {
        stores,
        fetched,
        run,
        request: (url: string, init?: RequestInit) => new LocalRequest(url, init),
        setStorageFailure: (value: 'open' | 'put' | null) => (storageFailure = value),
        setOffline: (value: boolean) => (offline = value),
        setStatus: (value: number) => (status = value),
    };
}

test('install precaches only the public shell without cookies', async () => {
    const sw = worker();
    await sw.run('install');
    const keys = [...sw.stores.get('delvionics-shell-v11')!.keys()].sort();
    assert.deepEqual(keys, [
        '/',
        '/accessibility.css',
        '/accessibility.js',
        '/app.js',
        '/connection.js',
        '/custom.js',
        '/deck.css',
        '/editor.css',
        '/editor.js',
        '/flight-tools.js',
        '/icons/apple-touch-icon.png',
        '/icons/icon-192.png',
        '/icons/icon-512.png',
        '/icons/maskable-512.png',
        '/layouts.js',
        '/manifest.webmanifest',
        '/mfd.css',
        '/render.js',
        '/widgets.css',
        '/widgets.js',
    ]);
});

test('telemetry, actions, pairing, enrollment and credentialed requests bypass the worker', async () => {
    const sw = worker();
    const bypass: [string, RequestInit][] = [
        ['/state', { headers: { Authorization: 'Bearer secret', 'X-Delvionics': '1' } }],
        ['/state', {}],
        ['/diagnostics', {}],
        ['/layout', {}],
        ['/layout', { method: 'POST', body: '{}' }],
        ['/events', { headers: { Accept: 'text/event-stream', 'X-Delvionics': '1' } }],
        ['/action', { method: 'POST', body: '{"name":"v_lights"}' }],
        ['/pair', { method: 'POST', body: '["123456"]' }],
        ['/remember', { method: 'POST', body: '{}' }],
        ['/forget', { method: 'POST', body: '{}' }],
        ['/deck.css', { headers: { Authorization: 'Bearer secret' } }],
        ['/?token=abc', {}],
        ['/sw.js', {}],
        ['https://example.com/deck.css', {}],
        ['/deck.css', { method: 'POST', body: 'x' }],
    ];
    for (const [url, init] of bypass) {
        const event = await sw.run('fetch', { request: sw.request(url, init) });
        assert.equal(event.response, undefined, `${init.method || 'GET'} ${url} must not be handled`);
    }
    assert.equal(sw.stores.size, 0, 'nothing may be cached');
});

test('shell is network first, cached on success, served from cache offline', async () => {
    const sw = worker();
    let event = await sw.run('fetch', { request: sw.request('/deck.css') });
    assert.equal(await (await event.response)!.text(), 'live /deck.css');
    assert.equal(sw.stores.get('delvionics-shell-v11')!.get('/deck.css'), 'live /deck.css');
    sw.setOffline(true);
    event = await sw.run('fetch', { request: sw.request('/deck.css') });
    assert.equal(await (await event.response)!.text(), 'live /deck.css');
    event = await sw.run('fetch', { request: sw.request('/render.js') });
    assert.equal((await event.response)!.type, 'error', 'uncached shell offline is a network error');
});

test('storage failures preserve a successful network response', async () => {
    for (const failure of ['open', 'put'] as const) {
        for (const hasOldCache of [false, true]) {
            const sw = worker();
            if (hasOldCache) sw.stores.set('delvionics-shell-v11', new Map([['/deck.css', 'old shell']]));
            sw.setStorageFailure(failure);
            const event = await sw.run('fetch', { request: sw.request('/deck.css') });
            assert.equal(await (await event.response)!.text(), 'live /deck.css');
        }
    }
});

test('failed responses are never cached', async () => {
    const sw = worker();
    sw.setStatus(401);
    const event = await sw.run('fetch', { request: sw.request('/app.js') });
    assert.equal((await event.response)!.status, 401);
    assert.equal(sw.stores.get('delvionics-shell-v11')!.has('/app.js'), false);
});

test('activate removes old Delvionics caches only', async () => {
    const sw = worker();
    sw.stores.set('stardeck-shell-v1', new Map());
    sw.stores.set('delvionics-shell-v7', new Map());
    sw.stores.set('unrelated', new Map());
    sw.stores.set('delvionics-shell-v11', new Map());
    await sw.run('activate');
    assert.deepEqual([...sw.stores.keys()].sort(), ['delvionics-shell-v11', 'unrelated']);
});

// ---------- Wake lock ----------

function sentinel() {
    const listeners: (() => void)[] = [];
    return {
        released: false,
        addEventListener: (type: string, handler: () => void) => type === 'release' && listeners.push(handler),
        release() {
            this.released = true;
            listeners.forEach((handler) => handler());
            return Promise.resolve();
        },
        // Simulates the browser or OS releasing the lock without a page call.
        systemRelease() {
            this.released = true;
            listeners.forEach((handler) => handler());
        },
    };
}

function page({ storage = new Map<string, string>(), wakeLock = 'ok', blockStorage = false } = {}) {
    const docHandlers: Record<string, () => void> = {};
    const locks: ReturnType<typeof sentinel>[] = [];
    let reject: Error | null = null;
    const document = {
        visibilityState: 'visible',
        addEventListener: (type: string, handler: () => void) => (docHandlers[type] = handler),
        getElementById: () => null,
        querySelector: () => null,
    };
    const navigator: {
        onLine: boolean;
        userAgent: string;
        platform: string;
        maxTouchPoints: number;
        wakeLock?: { request(type: string): Promise<ReturnType<typeof sentinel>> };
    } = { onLine: true, userAgent: 'Test', platform: 'Test', maxTouchPoints: 0 };
    if (wakeLock !== 'none') {
        navigator.wakeLock = {
            request: async (type: string) => {
                assert.equal(type, 'screen');
                await tick();
                if (reject) throw reject;
                const lock = sentinel();
                locks.push(lock);
                return lock;
            },
        };
    }
    const localStorage = {
        getItem: (key: string) => {
            if (blockStorage) throw new Error('SecurityError');
            return storage.has(key) ? storage.get(key) : null;
        },
        setItem: (key: string, value: string) => {
            if (blockStorage) throw new Error('SecurityError');
            storage.set(key, value);
        },
    };
    const context: vm.Context = {
        document,
        navigator,
        localStorage,
        isSecureContext: false,
        matchMedia: () => ({ matches: false }),
        addEventListener: () => {},
        setTimeout,
        Promise,
        Set,
        Boolean,
    };
    context.window = context;
    vm.createContext(context);
    vm.runInContext(fs.readFileSync(path.join(web, 'app.js'), 'utf8'), context, { filename: 'app.js' });
    return {
        app: context.delvionicsApp as Window['delvionicsApp'],
        storage,
        locks,
        document,
        navigator,
        fail: (error: Error | null) => (reject = error),
        fire: (type: string) => docHandlers[type]?.(),
    };
}

test('preference is remembered and restored on the next visit', async () => {
    const first = page();
    assert.equal(first.app.keepAwake, false);
    assert.equal(await first.app.setKeepAwake(true), true);
    assert.equal(first.storage.get('delvionics.keepAwake'), '1');
    assert.equal(first.app.wakeState, 'active');
    assert.equal(first.locks.length, 1);

    const second = page({ storage: first.storage });
    assert.equal(second.app.keepAwake, true);
    await tick();
    await tick();
    assert.equal(second.app.wakeState, 'active');

    await second.app.setKeepAwake(false);
    assert.equal(second.storage.get('delvionics.keepAwake'), '0');
    assert.equal(second.locks[0].released, true);
    assert.equal(second.app.wakeState, 'off');
});

test('hidden page releases, visible page re-acquires', async () => {
    const p = page();
    await p.app.setKeepAwake(true);
    p.document.visibilityState = 'hidden';
    p.locks[0].systemRelease();
    assert.equal(p.app.wakeState, 'waiting');
    p.fire('visibilitychange');
    assert.equal(p.locks.length, 1, 'no request while hidden');
    p.document.visibilityState = 'visible';
    p.fire('visibilitychange');
    await tick();
    await tick();
    assert.equal(p.locks.length, 2);
    assert.equal(p.app.wakeState, 'active');
});

test('a system release while visible retries on the next tap only', async () => {
    const p = page();
    await p.app.setKeepAwake(true);
    p.locks[0].systemRelease();
    assert.equal(p.app.wakeState, 'released');
    p.fire('pointerdown');
    await tick();
    await tick();
    assert.equal(p.locks.length, 2);
    assert.equal(p.app.wakeState, 'active');
    p.fire('pointerdown');
    await tick();
    assert.equal(p.locks.length, 2, 'no extra request while active');
});

test('unsupported browsers keep the preference and report it', async () => {
    const p = page({ wakeLock: 'none' });
    await p.app.setKeepAwake(true);
    assert.equal(p.app.wakeState, 'unsupported');
    assert.equal(p.storage.get('delvionics.keepAwake'), '1');
});

test('permission failure and other errors are reported without retry loops', async () => {
    const p = page();
    p.fail(Object.assign(new Error('blocked'), { name: 'NotAllowedError' }));
    await p.app.setKeepAwake(true);
    assert.equal(p.app.wakeState, 'denied');
    p.fire('pointerdown');
    await tick();
    assert.equal(p.app.wakeState, 'denied', 'denial waits for the user');
    p.fail(new Error('other'));
    await p.app.setKeepAwake(true);
    assert.equal(p.app.wakeState, 'error');
    p.fail(null);
    await p.app.setKeepAwake(true);
    assert.equal(p.app.wakeState, 'active');
});

test('concurrent requests create one lock and turning off mid-request releases it', async () => {
    const p = page();
    await Promise.all([p.app.setKeepAwake(true), p.app.setKeepAwake(true)]);
    assert.equal(p.locks.length, 1);
    await p.app.setKeepAwake(false);
    const q = page();
    const pending = q.app.setKeepAwake(true);
    await q.app.setKeepAwake(false);
    await pending;
    await tick();
    assert.equal(q.locks.length, 1);
    assert.equal(q.locks[0].released, true);
    assert.equal(q.app.wakeState, 'off');
});

test('blocked storage still applies the setting for this page', async () => {
    const p = page({ blockStorage: true });
    assert.equal(p.app.keepAwake, false);
    assert.equal(await p.app.setKeepAwake(true), false);
    assert.equal(p.app.wakeState, 'active');
});

// ---------- Custom tab layout ----------

function customPage(storage = new Map<string, string>(), blocked = false) {
    const context: vm.Context = {
        localStorage: {
            getItem: (key: string) => {
                if (blocked) throw new Error('SecurityError');
                return storage.has(key) ? storage.get(key) : null;
            },
            setItem: (key: string, value: string) => {
                if (blocked) throw new Error('SecurityError');
                storage.set(key, value);
            },
        },
        JSON,
        Number,
        String,
        Array,
        Error,
    };
    context.window = context;
    vm.createContext(context);
    vm.runInContext(fs.readFileSync(path.join(web, 'custom.js'), 'utf8'), context, { filename: 'custom.js' });
    // Arrays from the VM realm fail strict deep equality, so expose plain copies.
    const api = context.delvionicsCustom as Window['delvionicsCustom'];
    const custom = {
        get buttons(): CustomButton[] {
            return JSON.parse(JSON.stringify(api.buttons));
        },
        add: api.add.bind(api),
        remove: api.remove.bind(api),
        move: api.move.bind(api),
        rename: api.rename.bind(api),
        suggest: api.suggest.bind(api),
        ICONS: api.ICONS,
        LIMIT: api.LIMIT,
    };
    return { custom, storage };
}

test('custom buttons are added, renamed, moved, removed and restored', () => {
    const { custom, storage } = customPage();
    assert.equal(custom.buttons.length, 0);
    assert.equal(custom.add('v_emote_wave', '', 'emote'), true);
    assert.equal(custom.add('v_toggle_helmet', 'Helmet', 'helmet'), true);
    assert.equal(custom.buttons[0].label, 'Emote wave', 'empty labels get a readable default');
    custom.rename(0, '  Wave  ');
    custom.move(1, -1);
    assert.deepEqual(
        custom.buttons.map((b) => b.action),
        ['v_toggle_helmet', 'v_emote_wave'],
    );
    assert.equal(custom.buttons[1].label, 'Wave');
    custom.move(0, -1);
    custom.move(5, 1);
    assert.deepEqual(
        custom.buttons.map((b) => b.action),
        ['v_toggle_helmet', 'v_emote_wave'],
        'out-of-range moves do nothing',
    );

    const again = customPage(storage).custom;
    assert.deepEqual(again.buttons, custom.buttons);
    again.remove(0);
    again.remove(9);
    assert.deepEqual(
        again.buttons.map((b) => b.action),
        ['v_emote_wave'],
    );
});

test('custom labels and stored data are sanitized', () => {
    const bidi = String.fromCharCode(0x202e);
    const bell = String.fromCharCode(7);
    const storage = new Map([
        [
            'delvionics.custom',
            JSON.stringify([
                { action: 'v_ok', label: 'Ta' + bidi + 'b' + bell + 'let', icon: 'nope' },
                { action: '<img src=x>', label: 'bad' },
                { action: 'javascript:alert(1)', label: 'bad' },
                'junk',
                null,
                { action: 'v_long', label: 'x'.repeat(80), icon: 'helmet' },
            ]),
        ],
    ]);
    const { custom } = customPage(storage);
    assert.deepEqual(custom.buttons, [
        { action: 'v_ok', label: 'Tablet', icon: 'star' },
        { action: 'v_long', label: 'x'.repeat(24), icon: 'helmet' },
    ]);
    assert.throws(() => custom.add('bad name', 'x', 'star'));
    assert.throws(() => custom.add('', 'x', 'star'));
    const broken = customPage(new Map([['delvionics.custom', '{not json']])).custom;
    assert.equal(broken.buttons.length, 0);
});

test('custom layout has a limit and survives blocked storage', () => {
    const { custom } = customPage();
    for (let i = 0; i < custom.LIMIT; i++) custom.add('v_a' + i, '', 'star');
    assert.throws(() => custom.add('v_more', '', 'star'), /limit/);
    const blocked = customPage(new Map(), true).custom;
    assert.equal(blocked.add('v_lights', 'Lights', 'lights'), false, 'reports that it could not save');
    assert.equal(blocked.buttons.length, 1, 'still applies to this page');
});

test('offline state is reported', () => {
    const p = page();
    assert.equal(p.app.online(), true);
    p.navigator.onLine = false;
    assert.equal(p.app.online(), false);
});

test('old wake preference migrates and the current preference wins', () => {
    const storage = new Map([['stardeck.keepAwake', '1']]);
    assert.equal(page({ storage }).app.keepAwake, true);
    assert.equal(storage.get('delvionics.keepAwake'), '1');
    storage.set('delvionics.keepAwake', '0');
    assert.equal(page({ storage }).app.keepAwake, false);
});

test('old custom layouts migrate through validation without overwriting current layouts', () => {
    const previous = [{ action: 'v_lights', label: 'Lights', icon: 'lights' }];
    const storage = new Map([['stardeck.custom', JSON.stringify(previous)]]);
    assert.deepEqual(customPage(storage).custom.buttons, previous);
    assert.deepEqual(JSON.parse(storage.get('delvionics.custom')!), previous);
    storage.set('delvionics.custom', '[]');
    assert.deepEqual(customPage(storage).custom.buttons, []);
});

(async () => {
    for (const [name, body] of tests) {
        try {
            await body();
        } catch (error) {
            console.error(`FAIL ${name}`);
            throw error;
        }
    }
    console.log(`pwa tests passed (${tests.length})`);
})().catch((error) => {
    console.error(error);
    process.exitCode = 1;
});