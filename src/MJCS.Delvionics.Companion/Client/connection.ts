'use strict';

// Temporary credentials stay in memory. The browser manages persistent HttpOnly cookies.
let paired = false;
(() => {
    const dialog = document.querySelector<HTMLDialogElement>('dialog')!;
    let key = '';
    let remembered = false;
    let sample: DeckState = { connected: false, actions: [] };
    let pending = false;
    let generation = 0;
    let timer: ReturnType<typeof setTimeout> | undefined;

    function reset(message = '') {
        generation++;
        deckLayouts.reset();
        clearTimeout(timer);
        stop();
        wake?.();
        key = '';
        remembered = false;
        paired = false;
        sample = { connected: false, actions: [] };
        update(sample);
        window.deckFlightTools?.connection('unpaired');
        if (message) toast(message);
    }

    function request(path: string, body?: unknown) {
        return fetch(path, {
            method: body ? 'POST' : 'GET',
            headers: {
                'X-Delvionics': '1',
                ...(key ? { Authorization: 'Bearer ' + key } : {}),
                'Content-Type': 'application/json',
            },
            body: body ? JSON.stringify(body) : undefined,
            cache: 'no-store',
            redirect: 'error',
            credentials: 'same-origin',
            signal: AbortSignal.timeout(3500),
        });
    }

    // Live updates arrive on one streaming response (Server-Sent Events format read with fetch, so the
    // Authorization and X-Delvionics headers still apply). The server pushes only changed samples, at most
    // ten per second, plus a heartbeat every 15 s. One stream per tab. Replies from an old pairing are ignored.
    let stream: AbortController | null = null;
    let wake: (() => void) | null = null;
    let backoff = 1000;
    const SILENCE = 25000;
    const offline = () => ({ connected: false, actions: [] });

    function stop() {
        stream?.abort();
        stream = null;
    }

    // Resolves after a delay, or early when the network returns or the page becomes visible.
    function pause(ms: number) {
        return new Promise<void>((resolve) => {
            const done = () => {
                clearTimeout(timer);
                wake = null;
                resolve();
            };
            timer = setTimeout(done, ms);
            wake = done;
        });
    }

    // Starts the stream loop. Resolves true on the first sample or false if pairing is refused or unreachable.
    function connect(id: number) {
        let settle: ((value: boolean) => void) | null = null;
        const first = new Promise<boolean>((resolve) => (settle = resolve));
        run(id, (value) => {
            settle?.(value);
            settle = null;
        });
        return first;
    }

    async function run(id: number, settle: (value: boolean) => void) {
        while ((key || remembered) && id === generation) {
            if (document.hidden || navigator.onLine === false) {
                // Hidden tabs and offline devices hold no connection. Visibility and online events resume.
                settle(false);
                await pause(60000);
                continue;
            }
            const controller = new AbortController();
            window.deckFlightTools?.connection('connecting');
            stream = controller;
            let watchdog: ReturnType<typeof setTimeout> | undefined;
            const arm = () => {
                clearTimeout(watchdog);
                watchdog = setTimeout(() => controller.abort(), SILENCE);
            };
            try {
                arm();
                const response = await fetch('/events', {
                    headers: {
                        'X-Delvionics': '1',
                        Accept: 'text/event-stream',
                        ...(key ? { Authorization: 'Bearer ' + key } : {}),
                    },
                    cache: 'no-store',
                    redirect: 'error',
                    credentials: 'same-origin',
                    signal: controller.signal,
                });
                if (id !== generation) return;
                if (response.status === 401) {
                    clearTimeout(watchdog);
                    settle(false);
                    reset();
                    window.deckFlightTools?.connection('unauthorized');
                    options();
                    return;
                }
                if (!response.ok || !response.body) throw Error();
                await deckLayouts.load(remembered);
                if (id !== generation) return;
                const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
                let buffer = '';
                for (;;) {
                    const { value, done } = await reader.read();
                    if (done || id !== generation) break;
                    arm();
                    window.deckFlightTools?.connection('live', true);
                    buffer += value;
                    let end;
                    while ((end = buffer.indexOf('\n\n')) >= 0) {
                        const block = buffer.slice(0, end);
                        buffer = buffer.slice(end + 2);
                        // Ignore comments and retry hints. Each data line carries one complete JSON sample.
                        const data = block
                            .split('\n')
                            .filter((line) => line.startsWith('data: '))
                            .map((line) => line.slice(6))
                            .join('\n');
                        if (!data) continue;
                        const next = JSON.parse(data);
                        if (id !== generation) return;
                        paired = true;
                        sample = next;
                        backoff = 1000;
                        update(sample);
                        settle(true);
                    }
                }
            } catch {
                // Network loss, watchdog timeout or a malformed event. Fall through to reconnect.
            } finally {
                clearTimeout(watchdog);
                if (stream === controller) stream = null;
            }
            if (id !== generation) return;
            paired = false;
            window.deckFlightTools?.connection('reconnecting');
            sample = offline();
            update(sample);
            settle(false);
            await pause(backoff);
            backoff = Math.min(backoff * 2, 15000);
        }
    }

    // Release the connection while hidden or offline, and reconnect at once when the tab or network returns.
    document.addEventListener('visibilitychange', () => {
        if (document.hidden) stop();
        else {
            backoff = 1000;
            wake?.();
        }
    });
    window.addEventListener('offline', stop);
    window.addEventListener('online', () => {
        backoff = 1000;
        wake?.();
    });

    function deviceLabel() {
        const ua = navigator.userAgent;
        return /iPad/.test(ua)
            ? 'iPad'
            : /iPhone/.test(ua)
              ? 'iPhone'
              : /Android/.test(ua)
                ? /Mobile/.test(ua)
                    ? 'Android phone'
                    : 'Android tablet'
                : /Windows/.test(ua)
                  ? 'Windows browser'
                  : 'Browser';
    }

    async function remember(name: string) {
        const response = await request('/remember', { name: name.trim() || deviceLabel() });
        if (!response.ok) throw Error();
        // Drop the shared temporary key so desktop revocation applies to this tab immediately.
        reset();
        remembered = true;
    }

    async function pair(input: string, save = false, name = '') {
        let token = input.trim().split('#').pop()!;
        if (/^[0-9]{6}$/.test(token)) {
            const submit = dialog.querySelector<HTMLButtonElement>('form button')!;
            if (submit?.disabled) return;
            if (submit) submit.disabled = true;
            try {
                const response = await request('/pair', [token]);
                if (!response.ok) {
                    options('Invalid or expired code. Select Generate new code in Delvionics on the PC.');
                    return;
                }
                token = (await response.json()).token;
            } catch {
                options(
                    navigator.onLine === false
                        ? 'No network. Connect to the same network as the PC.'
                        : 'Could not reach the companion. Check the PC connection.',
                );
                return;
            }
        }
        if (!/^[A-Za-z0-9_-]{32}$/.test(token)) {
            options('Enter the six digits shown on the PC.');
            return;
        }
        reset();
        dialog.close();
        key = token;
        if (save) {
            try {
                await remember(name);
            } catch {
                toast('Could not save device. Paired for this tab only.');
            }
        }
        connect(generation);
    }

    // Commands are never queued, repeated, or inferred from telemetry changes.
    window.sendAction = async function (name: string) {
        if (deckLayouts.editing) return;
        if (navigator.onLine === false) {
            toast('No network. Actions are disabled.');
            return;
        }
        if (pending || !paired || !sample.connected || !(sample.actions || []).includes(name)) {
            toast('Action unavailable');
            return;
        }
        pending = true;
        const id = generation;
        try {
            const response = await request('/action', { name });
            if (!response.ok) throw Error();
            const result = await response.json();
            // Accepted actions stay silent. The next telemetry sample shows the result. Only failures are announced.
            if (generation === id && !result.success) toast(result.message || 'Rejected');
        } catch {
            if (generation === id) toast('No confirmation. Check the game before pressing again.');
        } finally {
            pending = false;
        }
    };

    window.options = function (message = '') {
        window.deckAccessibility?.beginDialog(dialog);
        dialog.innerHTML = `<div class="row"><h2>PC connection</h2><button class="push" id="done">Done</button></div>
            <p class="error" role="alert"></p><div id="connection"></div><section id="flightSettings"></section><section id="appSettings"></section>
            <p>Independent project. Neither endorsed nor supported by RSI or Cloud Imperium Games.</p>`;
        window.delvionicsApp?.settings(dialog.querySelector<HTMLElement>('#appSettings')!);
        window.deckFlightTools?.settings(dialog.querySelector<HTMLElement>('#flightSettings')!);
        dialog.querySelector<HTMLButtonElement>('#done')!.onclick = () => dialog.close();
        dialog.querySelector<HTMLElement>('.error')!.textContent = typeof message === 'string' ? message : '';
        const area = dialog.querySelector<HTMLElement>('#connection')!;
        if (paired) {
            area.innerHTML = '<p></p><div id="device"></div><button id="forget"></button>';
            area.querySelector<HTMLElement>('p')!.textContent = sample.connected
                ? 'Paired • Game connected'
                : 'Paired • Waiting for game telemetry';
            const forget = area.querySelector<HTMLButtonElement>('#forget')!;
            forget.textContent = remembered ? 'Forget this device' : 'Disconnect';
            if (!remembered) {
                const device = area.querySelector<HTMLElement>('#device')!;
                device.innerHTML =
                    '<label for="label">Device name</label><input type="text" id="label" maxlength="40"><button>Remember this device</button>';
                device.querySelector<HTMLInputElement>('input')!.value = deviceLabel();
                device.querySelector<HTMLButtonElement>('button')!.onclick = async (event) => {
                    (event.currentTarget as HTMLButtonElement).disabled = true;
                    try {
                        await remember(device.querySelector<HTMLInputElement>('input')!.value);
                        dialog.close();
                        if (await connect(generation)) toast('Device remembered');
                    } catch {
                        options('Could not save device. Try again.');
                    }
                };
            } else {
                area.querySelector<HTMLElement>('#device')!.textContent =
                    'Remembered for up to one year on this browser.' +
                    (window.deckLayouts?.hasSaved
                        ? ' Forgetting deletes this layout from the PC. Export it first.'
                        : '');
            }
            forget.onclick = async () => {
                forget.disabled = true;
                if (remembered) {
                    try {
                        const response = await request('/forget', {});
                        if (!response.ok && response.status !== 401) throw Error();
                    } catch {
                        options('Cannot forget while offline. Revoke this browser in Delvionics on the PC.');
                        return;
                    }
                }
                dialog.close();
                reset('Disconnected');
            };
            if (sample.connected && sample.actions?.length) {
                area.insertAdjacentHTML(
                    'beforeend',
                    `<form><label for="actions">Game actions</label>
                    <input type="search" aria-label="Filter actions" placeholder="Filter by name">
                    <select id="actions"></select><button type="button">Send once</button></form>`,
                );
                const select = area.querySelector<HTMLSelectElement>('select')!;
                const filter = area.querySelector<HTMLInputElement>('form input[type=search]')!;
                const send = area.querySelector<HTMLButtonElement>('form button')!;
                const names = sample.actions || [];
                filter.oninput = () => {
                    select.replaceChildren(
                        ...names
                            .filter((n) => n.toLowerCase().includes(filter.value.toLowerCase()))
                            .map((n) => new Option(n, n)),
                    );
                    send.disabled = !select.value;
                };
                filter.oninput!(new InputEvent('input'));
                area.querySelector<HTMLFormElement>('form')!.onsubmit = (event) => event.preventDefault();
                send.onclick = () => {
                    dialog.close();
                    sendAction(select.value);
                };
            }
        } else {
            area.innerHTML = `<p>Enter the code shown in Delvionics on the PC. Select Generate new code there for another, or scan its QR code.</p>
                <form><label for="pair">6-digit pairing code</label>
                <input type="text" inputmode="numeric" id="pair" autocomplete="one-time-code" placeholder="000000" required>
                <label class="remember"><input type="checkbox" id="remember" checked>Remember this device</label>
                <input id="label" type="text" maxlength="40" aria-label="Device name" placeholder="Device name">
                <button>Pair this device</button></form>`;
            const checkbox = area.querySelector<HTMLInputElement>('#remember')!;
            const label = area.querySelector<HTMLInputElement>('#label')!;
            label.value = deviceLabel();
            checkbox.onchange = () => {
                label.hidden = !checkbox.checked;
            };
            area.querySelector<HTMLFormElement>('form')!.onsubmit = (event) => {
                event.preventDefault();
                pair(area.querySelector<HTMLInputElement>('#pair')!.value, checkbox.checked, label.value);
            };
        }
        window.deckAccessibility.openDialog(dialog);
    };

    window.deckConnection = {
        async diagnostics() {
            const id = generation;
            const response = await request('/diagnostics');
            if (!response.ok) throw Error('Diagnostics unavailable');
            const data = await response.json();
            if (id !== generation) throw Error('Connection changed');
            return data;
        },
    };
    initializeLayouts(() => remembered);
    const supplied = location.hash.slice(1);
    if (supplied) history.replaceState(null, '', '/');
    render();
    // A normal visit first checks the saved credential. QR enrollment uses the same registry.
    remembered = true;
    if (supplied) {
        request('/state')
            .then((response) => {
                if (response.ok) connect(generation);
                else pair(supplied, true, deviceLabel());
            })
            .catch(() => options('Cannot reach the companion.'));
    } else connect(generation);
})();