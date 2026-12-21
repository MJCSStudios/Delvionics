'use strict';
// Browser-local preferences contain layouts and user-entered match rules, never credentials or telemetry history.
function createFlightTools() {
    const KEY = 'delvionics.flightTools.v1';
    const metrics = {
        fuel: 'Hydrogen fuel',
        quantumFuel: 'Quantum fuel',
        shields: 'Shields',
        hull: 'Hull',
        oxygen: 'Oxygen',
        health: 'Health',
        hunger: 'Food',
        thirst: 'Hydration',
    };
    const roles = ['', 'Pilot', 'Gunner', 'Crew', 'On foot', 'EVA'];
    let profiles: FlightProfile[] = [],
        rules: Record<string, AlertRule> = {},
        sound = false,
        muted = false,
        snapshot: DeckState = {},
        active = '';
    let dismissed = '',
        busy = false,
        audio: AudioContext | null = null,
        checking = false;
    let transport: TransportState = 'connecting',
        lastContact = 0,
        diagnosis: ConnectionDiagnosis | null = null;
    let diagnosticsEpoch = 0;
    const latched = new Set<string>(),
        played = new Map<string, number>();
    let root: HTMLElement | undefined;
    try {
        const raw = localStorage.getItem(KEY);
        if (raw && raw.length <= 3000000) {
            const saved = JSON.parse(raw);
            profiles = Array.isArray(saved.profiles)
                ? saved.profiles
                      .slice(0, 20)
                      .filter(
                          (p: FlightProfile) =>
                              p &&
                              typeof p.id === 'string' &&
                              typeof p.name === 'string' &&
                              p.name.length <= 40 &&
                              typeof p.ship === 'string' &&
                              p.ship.length <= 100 &&
                              roles.includes(p.role) &&
                              p.layout,
                      )
                : [];
            for (const key of Object.keys(metrics)) {
                const rule = saved.rules?.[key];
                if (
                    rule &&
                    typeof rule.enabled === 'boolean' &&
                    Number.isFinite(rule.threshold) &&
                    rule.threshold >= 0 &&
                    rule.threshold <= 100
                )
                    rules[key] = rule;
            }
            sound = saved.sound === true;
        }
    } catch {
        /* Blocked or malformed storage falls back to an empty library. */
    }

    function persist() {
        try {
            localStorage.setItem(KEY, JSON.stringify({ profiles, rules, sound }));
            return true;
        } catch {
            window.toast?.('Browser storage unavailable or full. Changes last until this page closes.');
            return false;
        }
    }

    function roleOf(s: DeckState) {
        return ['On foot', 'EVA'].includes(s.locomotion || '') ? s.locomotion : s.crewRole || '';
    }

    function matches(p: FlightProfile, s: DeckState) {
        return (
            !!s.connected &&
            !!(p.ship || p.role) &&
            (!p.ship || p.ship.toLowerCase() === (s.ship || '').toLowerCase()) &&
            (!p.role || p.role === roleOf(s))
        );
    }

    function suggestion() {
        // A ship-and-role match takes priority over a rule for just one of them.
        return profiles
            .filter((p: FlightProfile) => matches(p, snapshot))
            .sort((a, b) => Number(!!b.ship) + Number(!!b.role) - Number(!!a.ship) - Number(!!a.role))[0];
    }

    async function enableAudio() {
        try {
            const Audio = window.AudioContext || window.webkitAudioContext;
            if (!Audio) throw Error();
            audio ||= new Audio();
            await audio.resume();
            return audio.state === 'running';
        } catch {
            return false;
        }
    }

    function beep() {
        if (!sound || muted || !audio || audio.state !== 'running' || document.hidden) return;
        const oscillator = audio.createOscillator(),
            gain = audio.createGain();
        oscillator.frequency.value = 660;
        gain.gain.setValueAtTime(0.06, audio.currentTime);
        gain.gain.exponentialRampToValueAtTime(0.001, audio.currentTime + 0.25);
        oscillator.connect(gain).connect(audio.destination);
        oscillator.start();
        oscillator.stop(audio.currentTime + 0.25);
    }

    function update(next: DeckState) {
        if (!!snapshot.connected !== !!next.connected) invalidateDiagnostics();
        if (snapshot.ship !== next.ship || roleOf(snapshot) !== roleOf(next)) {
            dismissed = '';
            latched.clear();
        }
        snapshot = next;
        let audible = false;
        const messages = [];
        for (const [key, label] of Object.entries(metrics)) {
            const rule = rules[key],
                value = next[key as NumericKey];
            if (!next.connected || !rule?.enabled || typeof value !== 'number' || !Number.isFinite(value)) {
                latched.delete(key);
                continue;
            }
            // A three-point recovery margin prevents repeated alarms near a threshold.
            if (value > rule.threshold + 3) latched.delete(key);
            if (value <= rule.threshold && !latched.has(key)) {
                latched.add(key);
                if (!muted && sound && Date.now() - (played.get(key) || 0) >= 60000) {
                    played.set(key, Date.now());
                    audible = true;
                }
            }
            if (latched.has(key)) messages.push(`${label} ${Math.round(value)}% (alert at ${rule.threshold}%)`);
        }
        if (audible) beep();
        const banner = document.getElementById('telemetry-alerts');
        const message = messages.join(' • ');
        // Only announce changes, rather than every telemetry frame.
        if (banner && banner.textContent !== message) banner.textContent = message;
        paintSuggestion();
        paintDiagnostics();
    }

    function paintSuggestion() {
        const host = document.getElementById('profile-suggestion');
        const p = suggestion();
        const show = p && p.id !== active && p.id !== dismissed && !window.deckLayouts.editing;
        const key = show ? p.id : '';
        if (host && host.dataset.profile !== key) {
            host.dataset.profile = key;
            host.replaceChildren();
            if (show) {
                const text = document.createElement('span');
                text.textContent = `Suggested dashboard: ${p.name} `;
                host.append(
                    text,
                    button('Switch profile', () => apply(p)),
                    button('Dismiss', () => {
                        dismissed = p.id;
                        paintSuggestion();
                    }),
                );
            }
        }
        const notices = document.getElementById('flight-notices');
        if (notices) notices.hidden = !document.getElementById('telemetry-alerts')?.textContent && !show;
    }

    function button(label: string, action: () => void) {
        const b = document.createElement('button');
        b.type = 'button';
        b.className = 'mini';
        b.textContent = label;
        b.onclick = action;
        return b;
    }

    async function apply(p: FlightProfile) {
        if (busy) return;
        busy = true;
        try {
            await window.deckLayouts.applyProfile(p.layout);
            active = p.id;
            window.toast?.('Profile applied: ' + p.name);
        } catch (error) {
            window.toast?.(
                error !== null && typeof error === 'object' && 'message' in error && typeof error.message === 'string'
                    ? error.message
                    : 'Profile switch not confirmed. Reconnect and check your layout.',
            );
        } finally {
            busy = false;
            paintSuggestion();
            paintProfiles();
        }
    }

    function paintProfiles() {
        const list = root?.querySelector<HTMLElement>('#profile-list')!;
        if (!list) return;
        list.replaceChildren();
        for (const p of profiles) {
            const row = document.createElement('div'),
                label = document.createElement('span');
            row.className = 'profile-row';
            label.textContent = `${p.name}${active === p.id ? ' (applied)' : ''} — ${p.ship || 'Any ship'} / ${p.role || 'Any role'}`;
            row.append(
                label,
                button('Apply', () => apply(p)),
                button('Update layout', () => {
                    if (window.deckLayouts.editing) return window.toast?.('Finish editing first.');
                    p.layout = window.deckLayouts.capture();
                    persist();
                    window.toast?.('Profile updated from the current dashboard');
                }),
                button('Delete', () => {
                    profiles = profiles.filter((item) => item.id !== p.id);
                    if (active === p.id) active = '';
                    persist();
                    paintProfiles();
                    paintSuggestion();
                }),
            );
            list.append(row);
        }
    }

    // Editor saves, reloaded layouts and device resets invalidate the last profile application.
    function layoutChanged() {
        active = '';
        paintProfiles();
        paintSuggestion();
    }

    function settings(container: HTMLElement) {
        root = container;
        container.innerHTML = `<h3>Ship and role profiles</h3>
      <p class="hint">Save the current dashboard, then edit and save another layout for your next profile. Switching replaces this browser’s saved layout on the PC. Profiles and alert preferences stay in this browser.</p>
      <div id="profile-list"></div>
      <form id="profile-form"><label for="profile-name">Profile name</label><input id="profile-name" maxlength="40" required>
      <label for="profile-ship">Ship name (blank for any ship)</label><input id="profile-ship" maxlength="100">
      <label for="profile-role">Role</label><select id="profile-role"></select>
      <div class="tools-buttons"><button type="button" id="profile-context">Use current ship and role</button><button>Save current dashboard as profile</button></div></form>
      <h3>Telemetry alerts</h3><p class="hint">Alert at or below each percentage. Alerts clear three points above the threshold. Missing or disconnected readings never trigger alerts.</p>
      <form id="alert-form"><div id="alert-rules"></div><button>Save alert settings</button></form>
      <label class="remember"><input type="checkbox" id="alert-sound">Optional alert sound</label>
      <label class="remember"><input type="checkbox" id="alert-mute">Mute sounds for this session</label>
      <p class="hint">Sound needs a tap to enable after reopening the app and may be restricted by your browser. Visual alerts remain visible.</p>
      <h3>Connection diagnostics</h3><p id="connection-diagnostics" class="hint" role="status"></p>
      <button type="button" id="diagnostics-refresh">Check game connection</button>`;
        const select = container.querySelector<HTMLSelectElement>('#profile-role')!;
        for (const role of roles) select.add(new Option(role || 'Any role', role));
        container.querySelector<HTMLButtonElement>('#profile-context')!.onclick = () => {
            container.querySelector<HTMLInputElement>('#profile-ship')!.value = snapshot.ship || '';
            select.value = roles.includes(roleOf(snapshot) || '') ? roleOf(snapshot) || '' : '';
        };
        container.querySelector<HTMLFormElement>('#profile-form')!.onsubmit = (event) => {
            event.preventDefault();
            if (window.deckLayouts.editing) return window.toast?.('Save or cancel your layout draft first.');
            if (profiles.length >= 20) return window.toast?.('You can keep up to 20 profiles. Delete one first.');
            const name = container.querySelector<HTMLInputElement>('#profile-name')!.value.trim();
            if (!name) return;
            profiles.push({
                id: crypto.randomUUID(),
                name,
                ship: container.querySelector<HTMLInputElement>('#profile-ship')!.value.trim(),
                role: select.value,
                layout: window.deckLayouts.capture(),
            });
            persist();
            paintProfiles();
            paintSuggestion();
            container.querySelector<HTMLInputElement>('#profile-name')!.value = '';
        };
        const ruleList = container.querySelector<HTMLElement>('#alert-rules')!;
        for (const [key, label] of Object.entries(metrics)) {
            const row = document.createElement('div');
            row.className = 'alert-rule';
            row.innerHTML = `<label class="remember"><input type="checkbox" id="alert-${key}">${label}</label>
        <label for="threshold-${key}" class="sr-only">${label} alert percentage</label>
        <input id="threshold-${key}" type="number" min="0" max="100" step="1" required><span>%</span>`;
            row.querySelector<HTMLInputElement>('input[type=checkbox]')!.checked = rules[key]?.enabled || false;
            row.querySelector<HTMLInputElement>('input[type=number]')!.value = String(rules[key]?.threshold ?? 20);
            ruleList.append(row);
        }
        container.querySelector<HTMLFormElement>('#alert-form')!.onsubmit = (event) => {
            event.preventDefault();
            for (const key of Object.keys(metrics))
                rules[key] = {
                    enabled: container.querySelector<HTMLInputElement>('#alert-' + key)!.checked,
                    threshold: Number(container.querySelector<HTMLInputElement>('#threshold-' + key)!.value),
                };
            latched.clear();
            const stored = persist();
            update(snapshot);
            if (stored) window.toast?.('Alert settings saved');
        };
        const soundBox = container.querySelector<HTMLInputElement>('#alert-sound')!;
        soundBox.checked = sound;
        soundBox.onchange = async () => {
            sound = soundBox.checked;
            if (sound && !(await enableAudio())) window.toast?.('Sound unavailable. Visual alerts are still active.');
            if (sound) beep();
            persist();
        };
        const muteBox = container.querySelector<HTMLInputElement>('#alert-mute')!;
        muteBox.checked = muted;
        muteBox.onchange = () => {
            muted = muteBox.checked;
        };
        container.querySelector<HTMLButtonElement>('#diagnostics-refresh')!.onclick = check;
        paintProfiles();
        paintDiagnostics();
        check();
    }

    const gameText: Record<string, string> = {
        'needs-passphrase':
            'Telemetry passphrase missing. Add it in the PC tray settings or read the game profile again.',
        rejected: 'Game rejected the telemetry passphrase. Update it in the PC tray settings.',
        waiting:
            'Waiting for game telemetry. Start the game and enable Game Telemetry. Check the PC tray for setup details.',
        connected: 'Game telemetry connected.',
    };

    function paintDiagnostics() {
        const text = root?.querySelector<HTMLElement>('#connection-diagnostics')!;
        if (!text) return;
        let message;
        if (navigator.onLine === false) message = 'No network. Connect this device to the same network as your PC.';
        else if (document.hidden) message = 'Connection paused while this page is hidden. Return to resume.';
        else if (transport === 'unauthorized')
            message = 'Pairing expired or revoked. Pair again using a new code from the PC.';
        else if (transport !== 'live')
            message = diagnosis
                ? 'PC is reachable, but the live stream is reconnecting. Keep this page visible and check the PC tray if it does not recover.'
                : 'Live stream unavailable or reconnecting. Check that Delvionics is running and the PC is reachable. Certificate warnings must be resolved in your browser.';
        else
            message =
                'PC live stream connected. ' +
                (gameText[diagnosis?.telemetry || ''] ||
                    (snapshot.connected
                        ? gameText.connected
                        : 'Waiting for game telemetry. Check the PC tray for details.'));
        if (diagnosis?.telemetry === 'connected' && transport === 'live')
            message += ` ${diagnosis.availableActions} actions available. Unavailable controls can depend on seat, mode, or Game Telemetry Actions being disabled.`;
        if (lastContact) message += ` Last live contact: ${new Date(lastContact).toLocaleTimeString()}.`;
        text.textContent = message;
    }

    async function check() {
        if (checking) return;
        checking = true;
        const epoch = diagnosticsEpoch;
        const button = root?.querySelector<HTMLButtonElement>('#diagnostics-refresh')!;
        if (button) button.disabled = true;
        try {
            const result = await window.deckConnection.diagnostics();
            if (epoch === diagnosticsEpoch) diagnosis = result;
        } catch {
            if (epoch === diagnosticsEpoch) diagnosis = null;
        } finally {
            checking = false;
            if (button) button.disabled = false;
            paintDiagnostics();
        }
    }

    function connection(state: TransportState, contact = false) {
        if (transport !== state) invalidateDiagnostics();
        transport = state;
        if (contact) lastContact = Date.now();
        // A prior check cannot establish the state of a new connection.
        paintDiagnostics();
    }

    function invalidateDiagnostics() {
        diagnosticsEpoch++;
        diagnosis = null;
    }

    document.addEventListener(
        'pointerdown',
        () => {
            if (sound && !muted) enableAudio();
        },
        { once: true },
    );
    document.addEventListener('visibilitychange', paintDiagnostics);
    window.addEventListener('online', paintDiagnostics);
    window.addEventListener('offline', paintDiagnostics);
    return { settings, update, connection, layoutChanged, refresh: paintSuggestion };
}
window.deckFlightTools = createFlightTools();