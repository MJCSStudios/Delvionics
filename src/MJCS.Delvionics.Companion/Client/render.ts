// Responsive phone and tablet dashboard. No network or storage access in the view.
(() => {
    'use strict';

    const $ = <S extends string>(s: S) => document.querySelector(s) as DeckElement<S>,
        paths: Record<string, string> = {
            flight: 'M12 2 22 21 12 16 2 21Z M12 10V16',
            system: 'M12 2 21 6V12Q20 19 12 22Q4 19 3 12V6Z',
            map: 'M2 6 9 3 15 6 22 3V18L15 21 9 18 2 21Z M9 3V18M15 6V21',
            mission: 'M5 4H9V2H15V4H19V22H5Z M9 4V6H15V4M8 13 11 16 16 10',
            pilot: 'M16 7A4 4 0 1 1 8 7A4 4 0 1 1 16 7M4 22V19Q4 14 12 14T20 19V22Z',
            gear: 'M3 3H21M12 3V13M7 8H17M12 13A4.5 4.5 0 1 0 12.01 13M12 17V18',
            lights: 'M10 5Q23 4 22 12Q22 20 10 19Z M2 8 7 6M2 13 7 11M2 18 7 16',
            vtol: 'M3 20H21M12 16V3M6 9 12 3 18 9M4 12V16M20 12V16',
            door: 'M3 21V4H21V21M7 20V8H17V20M12 8V20',
            ping: 'M12 11V13M8 7Q3 12 8 17M16 7Q21 12 16 17M5 4Q-3 12 5 20M19 4Q27 12 19 20',
            boost: 'M4 13 12 5 20 13M4 20 12 12 20 20',
            hull: 'M12 2 21 7V17L12 22 3 17V7ZM3 7 12 12 21 7M12 12V22',
            fuel: 'M12 2Q5 11 5 15A7 7 0 0 0 19 15Q19 11 12 2Z',
            qt: 'M12 2 21 12 12 22 3 12ZM12 8 15 12 12 16 9 12Z',
            set: 'M3 6H9M13 6H21M3 17H13M17 17H21M9 3H13V9H9ZM13 14H17V20H13Z',
            cross: 'M12 1V7M12 17V23M1 12H7M17 12H23M12 4A8 8 0 1 0 12.01 4',
            wave: 'M1 13H6L9 4 14 20 17 13H23',
            star: 'M12 2 15 9 22 9.5 16.5 14 18.5 21 12 17 5.5 21 7.5 14 2 9.5 9 9Z',
            helmet: 'M4 15A8 8 0 0 1 20 15V20H4Z M7 15H17V12Q12 10 7 12Z',
            emote: 'M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12M8 14Q12 18 16 14M9 9V10M15 9V10',
            heart: 'M12 21C5 15 2 11.5 2 8A5 5 0 0 1 12 6A5 5 0 0 1 22 8C22 11.5 19 15 12 21Z',
            medical: 'M9 3H15V9H21V15H15V21H9V15H3V9H9Z',
            lungs: 'M12 3V12M12 12Q9 9 7 9Q3 9 3 15V20Q7 21 10 17V14M12 12Q15 9 17 9Q21 9 21 15V20Q17 21 14 17V14',
            food: 'M6 2V10M4 2V7Q4 10 6 10Q8 10 8 7V2M6 10V22M16 22V2Q20 4 20 11H16',
            drop: 'M12 2Q5 11 5 15A7 7 0 0 0 19 15Q19 11 12 2ZM8 15Q10 17 12 15T16 15',
            thermo: 'M10 14V4A2 2 0 0 1 14 4V14A4 4 0 1 1 10 14ZM12 9V17',
            hazard: 'M12 2 22 20H2ZM12 9V14M12 17V17.5',
            gravity: 'M12 3V15M7 10 12 15 17 10M4 20H20',
            gauge: 'M3 15A9 9 0 1 1 21 15M12 15 16 9M3 15H6M18 15H21',
            wallet: 'M3 7H19V20H3ZM3 7 15 3V7M15 12H21V16H15Z',
            law: 'M12 2 21 6V12Q20 19 12 22Q4 19 3 12V6ZM8 12 11 15 16 9',
            seat: 'M6 3H10V14H18V18H6ZM6 18V22M18 18V22',
            pill: 'M10.5 3.5A5 5 0 0 1 17.5 10.5L10.5 17.5A5 5 0 0 1 3.5 10.5ZM7 7 14 14',
            bolt: 'M13 2 4 14H11L10 22 20 9H13Z',
            // Tabler Icons (MIT, tabler.io/icons) outline paths, merged into one path each.
            tower: 'M11 12a1 1 0 1 0 2 0a1 1 0 1 0 -2 0 M16.616 13.924a5 5 0 1 0 -9.23 0 M20.307 15.469a9 9 0 1 0 -16.615 0 M9 21l3 -9l3 9 M10 19h4', // building-broadcast-tower
            cargo: 'M12 3l8 4.5l0 9l-8 4.5l-8 -4.5l0 -9l8 -4.5 M12 12l8 -4.5 M12 12l0 9 M12 12l-8 -4.5 M16 5.25l-8 4.5', // package
            mine: 'M13 8l-9.383 9.418a2.091 2.091 0 0 0 0 2.967a2.11 2.11 0 0 0 2.976 0l9.407 -9.385 M9 3h4.586a1 1 0 0 1 .707 .293l6.414 6.414a1 1 0 0 1 .293 .707v4.586a2 2 0 1 1 -4 0v-3l-5 -5h-3a2 2 0 1 1 0 -4', // pick
            flask: 'M9 3l6 0 M10 9l4 0 M10 3v6l-4 11a.7 .7 0 0 0 .5 1h11a.7 .7 0 0 0 .5 -1l-4 -11v-6', // flask
            swap: 'M16 3l4 4l-4 4 M10 7l10 0 M8 13l-4 4l4 4 M4 17l9 0', // switch-horizontal
            magnet: 'M4 13v-8a2 2 0 0 1 2 -2h1a2 2 0 0 1 2 2v8a2 2 0 0 0 6 0v-8a2 2 0 0 1 2 -2h1a2 2 0 0 1 2 2v8a8 8 0 0 1 -16 0 M4 8l5 0 M15 8l4 0', // magnet
            focus: 'M11.5 12a.5 .5 0 1 0 1 0a.5 .5 0 1 0 -1 0 M5 12a7 7 0 1 0 14 0a7 7 0 1 0 -14 0 M12 3l0 2 M3 12l2 0 M12 19l0 2 M19 12l2 0', // focus-2
            gimbal: 'M18 9l3 3l-3 3 M15 12h6 M6 9l-3 3l3 3 M3 12h6 M9 18l3 3l3 -3 M12 15v6 M15 6l-3 -3l-3 3 M12 3v6', // arrows-move
            weapon: 'M4 8v-2a2 2 0 0 1 2 -2h2 M4 16v2a2 2 0 0 0 2 2h2 M16 4h2a2 2 0 0 1 2 2v2 M16 20h2a2 2 0 0 0 2 -2v-2 M9 12l6 0 M12 9l0 6', // crosshair
            shield: 'M12 3a12 12 0 0 0 8.5 3a12 12 0 0 1 -8.5 15a12 12 0 0 1 -8.5 -15a12 12 0 0 0 8.5 -3', // shield
            lock: 'M5 13a2 2 0 0 1 2 -2h10a2 2 0 0 1 2 2v6a2 2 0 0 1 -2 2h-10a2 2 0 0 1 -2 -2v-6 M11 16a1 1 0 1 0 2 0a1 1 0 0 0 -2 0 M8 11v-4a4 4 0 1 1 8 0v4', // lock
            missile: 'M4 13a8 8 0 0 1 7 7a6 6 0 0 0 3 -5a9 9 0 0 0 6 -8a3 3 0 0 0 -3 -3a9 9 0 0 0 -8 6a6 6 0 0 0 -5 3 M7 14a6 6 0 0 0 -3 6a6 6 0 0 0 6 -3 M14 9a1 1 0 1 0 2 0a1 1 0 1 0 -2 0', // rocket
            radar: 'M11 12a1 1 0 1 0 2 0a1 1 0 1 0 -2 0 M15.51 15.56a5 5 0 1 0 -3.51 1.44 M18.832 17.86a9 9 0 1 0 -6.832 3.14 M12 12v9', // radar-2
            cooler: 'M10 4l2 1l2 -1 M12 2v6.5l3 1.72 M17.928 6.268l.134 2.232l1.866 1.232 M20.66 7l-5.629 3.25l.01 3.458 M19.928 14.268l-1.866 1.232l-.134 2.232 M20.66 17l-5.629 -3.25l-2.99 1.738 M14 20l-2 -1l-2 1 M12 22v-6.5l-3 -1.72 M6.072 17.732l-.134 -2.232l-1.866 -1.232 M3.34 17l5.629 -3.25l-.01 -3.458 M4.072 9.732l1.866 -1.232l.134 -2.232 M3.34 7l5.629 3.25l2.99 -1.738', // snowflake
            engine: 'M3 10v6 M12 5v3 M10 5h4 M5 13h-2 M6 10h2l2 -2h3.382a1 1 0 0 1 .894 .553l1.448 2.894a1 1 0 0 0 .894 .553h1.382v-2h2a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-2v-2h-3v2a1 1 0 0 1 -1 1h-3.465a1 1 0 0 1 -.832 -.445l-1.703 -2.555h-2v-6', // engine
            sensor: 'M5 6a1 1 0 0 1 1 -1h12a1 1 0 0 1 1 1v12a1 1 0 0 1 -1 1h-12a1 1 0 0 1 -1 -1l0 -12 M9 9h6v6h-6l0 -6 M3 10h2 M3 14h2 M10 3v2 M14 3v2 M21 10h-2 M21 14h-2 M14 21v-2 M10 21v-2', // cpu
        };
    const icon = (k: string) =>
        `<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="${paths[k]}"/></svg>`;

    const pages = ['Flight', 'Systems', 'Navigation', 'Mission', 'Player', 'Custom'];
    const pageIcons = ['flight', 'system', 'map', 'mission', 'pilot', 'star'];
    const CUSTOM = 5;
    const custom = () => window.delvionicsCustom;
    let editing = false;
    const meters: Meter[] = [
        ['Shields', 'system', 'shields', '#62baff'],
        ['Hull', 'hull', 'hull', '#54e3da'],
        ['Hydrogen', 'fuel', 'fuel', '#54e3da'],
        ['Quantum fuel', 'qt', 'quantumFuel', '#bc9aff'],
        ['Boost reserve', 'boost', 'boostReserve', '#ffb354'],
    ];
    const keys: ActionControl[] = [
        ['Landing gear', 'gear', 'v_toggle_landing_system', 'gear', 'Up', 'Down'],
        ['Lights', 'lights', 'v_lights', 'lights', 'Off', 'On'],
        ['VTOL', 'vtol', 'v_vtol_toggle', 'vtol', 'Off', 'On'],
        ['Doors', 'door', 'v_toggle_all_doors', 'doors', 'Closed', 'Open'],
        ['Radar ping', 'ping', 'v_invoke_ping'],
    ];
    const modes: ActionControl[] = [
        ['Master mode', 'flight', 'v_master_mode_cycle', 'masterMode'],
        ['Operator mode', 'cross', 'v_operator_mode_cycle_forward', 'operatorMode'],
        ['Quantum drive', 'qt', 'v_set_quantum_mode', 'quantumState'],
    ];
    // Player gauges. All of them fall when things get worse, so the ship LOW and CRIT thresholds apply.
    const vitals: Meter[] = [
        ['Health', 'medical', 'health', '#54e3da'],
        ['Oxygen', 'lungs', 'oxygen', '#62baff'],
        ['Food', 'food', 'hunger', '#bc9aff'],
        ['Hydration', 'drop', 'thirst', '#62baff'],
    ];
    const readings: Reading[] = [
        ['Heart rate', 'heartRate', ' bpm', 0],
        ['Body temp', 'bodyTemperature', ' °C', 1],
    ];
    const surroundings: Reading[] = [
        ['Gravity', 'gravity', ' G', 2],
        ['Pressure', 'pressure', ' atm', 2],
        ['Outside', 'outsideTemperature', ' °C', 0],
        ['Radiation', 'radiation', '', 2],
    ];
    // Power groups report on or off only. The game sends no level or distribution.
    const powerGroups: [label: string, key: BooleanKey, icon?: string][] = [
        ['Power plant', 'powerPlants', 'bolt'],
        ['Engines', 'powerEngines', 'engine'],
        ['Weapons', 'powerWeapons', 'weapon'],
        ['Coolers', 'powerCoolers', 'cooler'],
        ['Life support', 'powerLifeSupport', 'lungs'],
        ['Gravity', 'powerGravity', 'gravity'],
        ['Sensors', 'powerSensors', 'sensor'],
        ['Shield gen.', 'powerShieldGenerators', 'shield'],
        ['Shield emit.', 'powerShieldEmitters', 'shield'],
    ];
    const panelLamps: [string, StringKey][] = [
        ['PWR', 'powerLamp'],
        ['WPN', 'weaponsLamp'],
        ['THR', 'thrustersLamp'],
        ['SHLD', 'shieldsLamp'],
        ['COOL', 'coolingLamp'],
        ['QDRV', 'quantumLamp'],
        ['RADR', 'radarLamp'],
    ];
    const intoxication = ['Sober', 'Mildly intoxicated', 'Intoxicated', 'Overdosed'];
    const lamps: [label: string, key: BooleanKey, icon?: string][] = [
        ['Hit', 'hit', 'hazard'],
        ['Prox', 'proximity', 'radar'],
        ['MSL', 'missile', 'missile'],
    ];
    const instruments: Reading[] = [
        ['Speed', 'speed', ' m/s'],
        ['Heading', 'heading', '°'],
        ['Altitude', 'altitude', ' m'],
        ['Radar alt', 'radarAltitude', ' m'],
        ['Vertical spd', 'verticalSpeed', ' m/s', 1],
        ['Atmosphere', 'density', ' kg/m³', 3],
    ];
    const dialog = $('dialog');
    const missing = '—';
    let page = 0;
    let snapshot: DeckState = {};
    let selected = 0;
    let style = 'Ring';
    let timer: ReturnType<typeof setTimeout> | undefined;
    const history: number[] = [];

    // Only static labels, IDs and numeric indexes enter markup. Game data is assigned as text.
    function put(selector: string, value: unknown) {
        const target = $(selector);
        if (!target) return;
        const text = value === '' || value == null ? missing : String(value);
        if (target.textContent !== text) target.textContent = text;
    }

    function format(n: unknown, unit = '', decimals = 0) {
        return typeof n === 'number' && Number.isFinite(n)
            ? n.toLocaleString(undefined, { maximumFractionDigits: decimals }) + unit
            : missing;
    }

    // Round a bearing through north without displaying 360 degrees.
    function instrumentValue(key: NumericKey, unit: string, decimals = 0) {
        const value = snapshot[key];
        if (key !== 'heading' || !(typeof value === 'number' && Number.isFinite(value)))
            return format(value, unit, decimals);
        return String(((Math.round(value) % 360) + 360) % 360).padStart(3, '0') + unit;
    }

    function duration(seconds: number | null | undefined) {
        if (!(typeof seconds === 'number' && Number.isFinite(seconds))) return missing;
        const time = Math.max(0, Math.floor(seconds));
        return [Math.floor(time / 3600), Math.floor(time / 60) % 60, time % 60]
            .map((n) => String(n).padStart(2, '0'))
            .join(':');
    }

    function metric(index: number) {
        // During spool-up show thrust. At full output and at rest track reserves.
        const spooling =
            index === 4 &&
            typeof snapshot.boostOutput === 'number' &&
            Number.isFinite(snapshot.boostOutput) &&
            snapshot.boostOutput < 100;
        const [label, , key, color] = meters[index];
        const raw = snapshot[spooling ? 'boostOutput' : key];
        const value = typeof raw === 'number' && Number.isFinite(raw) ? Math.max(0, Math.min(raw, 100)) : null;
        const warning = value === null || spooling ? '' : value <= 15 ? 'CRIT ' : value <= 30 ? 'LOW ' : '';
        return {
            name: spooling ? 'Boost output' : label,
            value,
            warning,
            color: warning === 'CRIT ' ? '#ff6969' : warning ? '#ffb354' : color,
        };
    }

    function hud() {
        return `<button class="hud" aria-label="Flight instruments">
      ${strip(instruments.slice(0, 3))}
      ${strip(instruments.slice(3))}
    </button>`;
    }

    function status() {
        return `<section class="status"><h2>${icon('wave')} Ship status</h2>
        ${meters
            .map(
                ([, symbol], i) => `<button class="meter" data-gauge="${i}">
            <div class="row">${icon(symbol)}<span></span><b class="push"></b></div><i class="bar"></i>
        </button>`,
            )
            .join('')}</section>`;
    }

    function indicators() {
        return lamps.map(([title, id]) => `<span class="lamp" id="${id}">${title}</span>`).join('');
    }

    function controls() {
        return `<div class="row sub"><h2>Quick controls</h2><div class="push"></div>${indicators()}</div>
        <div class="keys">${keys
            .map(
                ([label, symbol, action]) =>
                    `<button disabled class="key" data-action="${action}">${icon(symbol)}${label}<small></small></button>`,
            )
            .join('')}
            <button class="key" data-gauge="4">${icon('boost')}Boost<small id="boost"></small></button>
        </div>`;
    }

    function modeButtons() {
        return `<div class="modes">${modes
            .map(
                ([label, symbol, action, id]) =>
                    `<button class="mode" disabled data-action="${action}">${icon(symbol)}<div>
            <small>${label}</small><b id="${id}"></b></div><span class="push wide">›</span></button>`,
            )
            .join('')}</div>`;
    }

    function card(symbol: string, label: string, id: string) {
        return `<section><h2>${icon(symbol)}${label}</h2><div class="big" id="${id}"></div><p id="${id}Detail"></p></section>`;
    }

    function content() {
        switch (page) {
            case 0:
                return `<div class="top">${hud()}${status()}</div>${controls()}${modeButtons()}`;
            case 1:
                return `<div class="top"><div class="details">
            <section><h2>${icon('wave')} Annunciators</h2><div class="big row">${indicators()}</div>
            <p id="warnings"></p></section>
            <button class="mode" id="moreActions">Pairing &amp; actions ›</button>
            <button class="mode" id="expand">Expand gauge ›</button></div>${status()}</div>
            <section><h2>${icon('bolt')} Power</h2>
              <div class="power">${powerGroups.map(([label, key]) => `<div class="tile" id="${key}"><small>${label}</small><b></b></div>`).join('')}</div>
              <div class="row panel">${panelLamps.map(([label, key]) => `<span class="lamp" id="${key}">${label}</span>`).join('')}</div>
              <p id="powerHint"></p></section>`;
            case 2:
                return (
                    card('map', 'Current location', 'location') + card('qt', 'Quantum drive', 'drive') + modeButtons()
                );
            case 3:
                return card('mission', 'Tracked contract', 'mission') + card('wave', 'Time remaining', 'clock');
            case 4:
                return playerPage();
            case CUSTOM:
                return customPage();
        }
    }

    function strip(items: [label: string, key: NumericKey, unit?: string, decimals?: number][]) {
        return `<div class="strip">${items.map(([label, id]) => `<div><small>${label}</small><b id="${id}"></b></div>`).join('')}</div>`;
    }

    // Player identity, wallet, situation, vitals and surroundings. Values are filled in by refresh() as text.
    function playerPage() {
        return `<div class="top"><div class="details">
        ${card('pilot', 'Player', 'pilot')}
        ${card('wallet', 'Wallet', 'uec')}
        ${card('seat', 'Situation', 'situation')}
        ${card('law', 'Jurisdiction', 'jurisdiction')}
      </div>
      <section class="status"><h2>${icon('heart')} Vitals</h2>
        ${vitals
            .map(
                ([, symbol], i) => `<div class="meter" data-vital="${i}">
            <div class="row">${icon(symbol)}<span></span><b class="push"></b></div><i class="bar"></i></div>`,
            )
            .join('')}
        ${strip([...readings.map(([label, key]): [string, NumericKey] => [label, key]), ['Intoxication', 'intoxication']])}
      </section></div>
      <section><h2>${icon('hazard')} Surroundings</h2><div class="big" id="breathable"></div>
        ${strip(surroundings.map(([label, key]) => [label, key]))}</section>
      ${card('wave', 'Game', 'gameState')}`;
    }

    function vital(index: number) {
        const [label, , key, color] = vitals[index];
        const raw = snapshot[key];
        const value = typeof raw === 'number' && Number.isFinite(raw) ? Math.max(0, Math.min(raw, 100)) : null;
        const warning = value === null ? '' : value <= 15 ? 'CRIT ' : value <= 30 ? 'LOW ' : '';
        return { name: label, value, warning, color: warning === 'CRIT ' ? '#ff6969' : warning ? '#ffb354' : color };
    }

    function refreshPower(s: DeckState) {
        let known = 0;
        for (const [, key] of powerGroups) {
            const tile = $('#' + key);
            if (!tile) continue;
            const value = key ? s[key] : undefined;
            if (value != null) known++;
            tile.classList.toggle('on', value === true);
            tile.classList.toggle('off', value === false);
            put('#' + key + ' b', value == null ? missing : value ? 'On' : 'Off');
        }
        const faults = [];
        for (const [label, key] of panelLamps) {
            const lamp = $('#' + key);
            if (!lamp) continue;
            const state = s[key] || '';
            for (const name of ['ok', 'off', 'minor', 'major']) lamp.classList.toggle(name, state === name);
            lamp.title =
                { ok: 'Normal', off: 'Powered off', minor: 'Minor fault', major: 'Major fault' }[state] || 'Unknown';
            put('#' + key, label + (state ? '' : ' ?'));
            if (state === 'minor' || state === 'major') faults.push(label + ' ' + state);
        }
        put(
            '#powerHint',
            faults.length
                ? 'Faults: ' + faults.join(' • ')
                : known
                  ? 'On or off per system. The game does not report power levels.'
                  : 'No power data from this ship or seat.',
        );
    }

    function refreshPlayer(s: DeckState) {
        put('#uec', typeof s.uec === 'number' && Number.isFinite(s.uec) ? s.uec.toLocaleString() + ' UEC' : missing);
        put('#uecDetail', 'United Earth Credits');
        put('#situation', [s.locomotion, s.seat].filter(Boolean).join(' • '));
        put('#situationDetail', s.crewRole ? 'Crew role • ' + s.crewRole : 'Not seated');
        put('#jurisdiction', s.jurisdiction || (s.armistice == null ? '' : 'No jurisdiction'));
        put(
            '#jurisdictionDetail',
            s.armistice === true ? 'Armistice zone' : s.armistice === false ? 'Outside armistice' : 'Unknown zone',
        );
        vitals.forEach((_, i) => {
            const { value, name, warning, color } = vital(i);
            const selector = `.meter[data-vital="${i}"]`;
            const tile = $(selector);
            if (!tile) return;
            tile.style.setProperty('--ink', value === null ? '#8199a9' : color);
            tile.style.setProperty('--p', (value ?? 0) + '%');
            put(selector + ' span', name);
            put(selector + ' b', warning + format(value, '%'));
        });
        for (const [, key, unit, decimals] of [...readings, ...surroundings])
            put('#' + key, format(s[key], unit, decimals));
        put(
            '#intoxication',
            typeof s.intoxication === 'number' && Number.isInteger(s.intoxication)
                ? intoxication[s.intoxication]
                : missing,
        );
        $('#intoxication')?.classList.toggle('alert', s.intoxication != null && s.intoxication >= 2);
        const air = $('#breathable');
        put('#breathable', s.breathable === true ? 'Breathable air' : s.breathable === false ? 'Helmet needed' : '');
        air?.classList.toggle('alert', s.breathable === false);
    }

    // Only indexes and static strings enter markup. Labels, action names and icons are filled in by fillCustom().
    function customPage() {
        const list = custom()?.buttons ?? [];
        if (editing) {
            return `<section><h2>${icon('set')} Edit custom buttons</h2>
        <ol class="custom-list">${list
            .map(
                (
                    _,
                    i,
                ) => `<li class="row" data-index="${i}"><span class="custom-icon"></span><div><b class="custom-label"></b><small class="custom-action"></small></div>
            <span class="push"></span><button class="mini" data-move="-1" aria-label="Move up">▲</button><button class="mini" data-move="1" aria-label="Move down">▼</button>
            <button class="mini" data-rename>Rename</button><button class="mini danger" data-remove>Remove</button></li>`,
            )
            .join('')}</ol>
        <p id="customHint"></p>
        <div class="custom-bar"><button class="mode" id="customAdd">${icon('star')}Add a button</button><button class="mode" id="customDone">Done</button></div></section>`;
        }
        return `<div class="keys custom">${list
            .map(
                (_, i) =>
                    `<button disabled class="key" data-index="${i}"><span class="custom-icon"></span><span class="custom-label"></span><small></small></button>`,
            )
            .join('')}</div>
      <p id="customHint"></p>
      <div class="custom-bar"><button class="mode" id="customAdd">${icon('star')}Add a button</button>${list.length ? '<button class="mode" id="customEdit">Edit buttons</button>' : ''}</div>`;
    }

    function fillCustom() {
        const list = custom()?.buttons ?? [];
        document.querySelectorAll<HTMLElement>('main [data-index]').forEach((element) => {
            const item = list[Number(element.dataset.index)];
            if (!item) return;
            element.querySelector<HTMLElement>('.custom-icon')!.innerHTML = icon(paths[item.icon] ? item.icon : 'star');
            element.querySelector<HTMLElement>('.custom-label')!.textContent = item.label;
            const action = element.querySelector<HTMLElement>('.custom-action')!;
            if (action) action.textContent = item.action;
            // Normal mode only: the shared click and enable logic applies to anything with data-action.
            if (!editing) element.dataset.action = item.action;
        });
        $('#customAdd').onclick = addCustom;
        if ($('#customEdit'))
            $('#customEdit').onclick = () => {
                editing = true;
                render();
            };
        if ($('#customDone'))
            $('#customDone').onclick = () => {
                editing = false;
                render();
            };
        document.querySelectorAll<HTMLElement>('main .custom-list li').forEach((row) => {
            const index = Number(row.dataset.index);
            row.querySelectorAll<HTMLButtonElement>('[data-move]').forEach((button) => {
                button.onclick = () => {
                    saved(custom().move(index, Number(button.dataset.move)));
                    render();
                };
            });
            row.querySelector<HTMLButtonElement>('[data-rename]')!.onclick = () => renameCustom(index);
            row.querySelector<HTMLButtonElement>('[data-remove]')!.onclick = () => {
                saved(custom().remove(index));
                render();
            };
        });
    }

    function saved(ok: boolean) {
        if (!ok) toast('Browser storage is blocked. This layout lasts until the page closes.');
    }

    // The list of choices is exactly what the game currently advertises. Names never come from the page itself.
    function addCustom() {
        const actions = Array.isArray(snapshot.actions) ? snapshot.actions : [];
        if (!paired || !snapshot.connected || !actions.length) {
            modal(
                'Add a button',
                '<p>Connect to the game first. The list of available actions comes from the game, and depends on your seat and mode.</p>',
            );
            return;
        }
        if ((custom()?.buttons.length ?? 0) >= (custom()?.LIMIT ?? 0)) {
            modal('Add a button', '<p>The Custom tab is full. Remove a button first.</p>');
            return;
        }
        modal(
            'Add a button',
            `<form id="customForm"><label for="customFilter">Find an action</label>
      <input type="search" id="customFilter" placeholder="For example emote or helmet" autocomplete="off">
      <select id="customAction" aria-label="Action"></select><p id="customCount"></p>
      <label for="customName">Button label</label><input type="text" id="customName" maxlength="24">
      <label for="customIcon">Icon</label><select id="customIcon">${custom()
          .ICONS.map((name) => `<option value="${name}">${name[0].toUpperCase() + name.slice(1)}</option>`)
          .join('')}</select>
      <button type="submit" id="customSave">Add button</button></form>`,
        );
        const filter = $('#customFilter');
        const select = $('#customAction');
        const name = $('#customName');
        let typed = false;
        name.oninput = () => {
            typed = name.value.trim().length > 0;
        };
        select.onchange = () => {
            if (!typed) name.value = custom().suggest(select.value);
        };
        filter.oninput = () => {
            const words = filter.value.toLowerCase().split(/ +/).filter(Boolean);
            const matches = actions.filter((n) => words.every((w) => n.toLowerCase().includes(w)));
            select.replaceChildren(...matches.map((n) => new Option(n, n)));
            put('#customCount', matches.length + ' of ' + actions.length + ' game actions');
            $('#customSave').disabled = !select.value;
            select.onchange!(new Event('change'));
        };
        filter.oninput!(new InputEvent('input'));
        $('#customForm').onsubmit = (event) => {
            event.preventDefault();
            if (!select.value) return;
            saved(custom().add(select.value, name.value, $('#customIcon').value));
            dialog.close();
            render();
            toast('Button added');
        };
        filter.focus();
    }

    function renameCustom(index: number) {
        const item = custom()?.buttons[index];
        if (!item) return;
        modal(
            'Rename button',
            '<form id="renameForm"><label for="renameInput">Button label</label><input type="text" id="renameInput" maxlength="24"><button type="submit">Save</button></form>',
        );
        const input = $('#renameInput');
        input.value = item.label;
        $('#renameForm').onsubmit = (event) => {
            event.preventDefault();
            saved(custom().rename(index, input.value));
            dialog.close();
            render();
        };
        input.focus();
    }

    // Navigation rebuilds the active page. Polling only edits its values and enabled states.
    function render() {
        const focused = window.deckAccessibility?.capture();
        $('#settings').onclick = () => options();
        $('#settings').innerHTML = icon('set');
        $('header button.push').onclick = game;
        if (deckLayouts.mount()) {
            refresh();
            window.deckAccessibility?.restore(focused);
            return;
        }
        $('nav div').innerHTML = pages
            .map(
                (label, i) =>
                    `<button class="${i === page ? 'active' : ''}" aria-current="${i === page ? 'page' : 'false'}">
            ${icon(pageIcons[i])}<span>${label}</span></button>`,
            )
            .join('');
        document.querySelectorAll<HTMLButtonElement>('nav button').forEach((button, i) => {
            button.onclick = () => {
                page = i;
                render();
                window.scrollTo(0, 0);
            };
        });
        $('main').innerHTML = `<div class="row title"><h1>${pages[page]}${page ? '' : ' deck'}</h1>
        <span class="ship push">${icon('flight')} <span id="ship"></span></span></div>
        <div class="details">${content()}</div>`;
        if (!page) {
            // Preserve the mockup's compact vertical rhythm on the flight deck.
            $('main > .details').style.display = 'block';
            $('.hud').onclick = showInstruments;
        }
        if (page === CUSTOM) fillCustom();
        if (page === 1) {
            $('#moreActions').onclick = () => options();
            $('#expand').onclick = () => gauge(selected);
        }
        document.querySelectorAll<HTMLButtonElement>('[data-gauge]').forEach((button) => {
            button.onclick = () => gauge(Number(button.dataset.gauge));
        });
        document.querySelectorAll<HTMLButtonElement>('main [data-action]').forEach((button) => {
            button.onclick = () => {
                const name = button.dataset.action || '';
                if (available(name)) sendAction(name);
            };
        });
        refresh();
        window.deckAccessibility?.restore(focused);
    }

    // Offline devices never offer actions, even if the last sample listed them.
    const online = () => window.delvionicsApp?.online() ?? navigator.onLine !== false;

    function available(name: string) {
        return (
            online() &&
            paired &&
            snapshot.connected === true &&
            Array.isArray(snapshot.actions) &&
            snapshot.actions.includes(name)
        );
    }

    function refresh() {
        const s = snapshot;
        const connection = !online() ? 'No network' : !paired ? 'Pair PC' : s.connected ? 'Live' : 'Offline';
        put('header .tag', connection);
        window.deckAccessibility?.connection(connection);
        window.deckAccessibility?.warnings(s);
        put('header .fps', format(s.fps, ' FPS'));
        put('#ship', s.ship);
        if (deckLayouts.refresh(s)) {
            refreshDialog(s, connection);
            return;
        }
        if (page === 0) {
            for (const [, key, unit, decimals] of instruments) put('#' + key, instrumentValue(key, unit, decimals));
            for (const [, , action, key, off, on] of keys) {
                const selector = `main [data-action="${action}"]`;
                const value = key ? s[key] : undefined;
                window.deckAccessibility?.toggle($(selector), value);
                $(selector).classList.toggle('on', value === true);
                put(selector + ' small', !key ? 'Pulse' : value == null ? missing : value ? on : off);
            }
            put('#boost', format(metric(4).value, '%'));
        }
        if (page <= 1) {
            const active = [];
            for (const [name, key] of lamps) {
                const value = s[key];
                $('#' + key).classList.toggle('warn', value === true);
                put('#' + key, name + (value == null ? ' ?' : ''));
                if (value)
                    active.push(
                        (
                            { hit: 'Impact', proximity: 'Proximity alert', missile: 'Missile warning' } as Partial<
                                Record<BooleanKey, string>
                            >
                        )[key],
                    );
            }
            put(
                '#warnings',
                active.join(' • ') ||
                    (lamps.every(([, key]) => s[key] === false) ? 'All clear' : 'Incomplete telemetry'),
            );
            meters.forEach((_, i) => {
                const { value, name, warning, color } = metric(i);
                const selector = `.meter[data-gauge="${i}"]`;
                const tile = $(selector);
                tile.style.setProperty('--ink', value === null ? '#8199a9' : color);
                tile.style.setProperty('--p', (value ?? 0) + '%');
                put(selector + ' span', name);
                put(selector + ' b', warning + format(value, '%'));
            });
        }
        for (const [, , , key] of modes) put('#' + key, key ? s[key] : undefined);
        document.querySelectorAll<HTMLButtonElement>('main [data-action]').forEach((button) => {
            button.disabled = !available(button.dataset.action || '');
        });
        put('#location', s.location);
        put('#drive', s.quantumState);
        put('#driveDetail', 'Quantum fuel • ' + format(s.quantumFuel, '%'));
        put('#mission', s.mission);
        put('#missionDetail', format(s.completed) + ' of ' + format(s.total) + ' objectives complete');
        put('#clock', duration(s.secondsLeft));
        put('#pilot', s.pilot);
        if (page === 4) refreshPlayer(s);
        if (page === 1) refreshPower(s);
        put('#pilotDetail', 'CrimeStat • ' + format(s.crimeStat));
        if (page === CUSTOM) {
            const count = custom()?.buttons.length ?? 0;
            const offered = Array.isArray(s.actions) ? s.actions : [];
            const unavailable = (custom()?.buttons ?? []).filter((item) => !offered.includes(item.action)).length;
            put(
                '#customHint',
                !count
                    ? 'No custom buttons yet. Add any action the game offers, such as emotes or your helmet.'
                    : !online()
                      ? 'No network. Actions are disabled.'
                      : !paired || !s.connected
                        ? 'Buttons enable when the game is connected.'
                        : unavailable
                          ? unavailable +
                            ' grey button' +
                            (unavailable > 1 ? 's are' : ' is') +
                            ' not offered by the game in this seat or mode.'
                          : 'Each tap sends one action. Check the game for the result.',
            );
        }
        put('#gameState', s.gameState);
        put('#gameStateDetail', connection + ' • ' + format(s.fps, ' FPS'));
        refreshDialog(s, connection);
    }

    function refreshDialog(s: DeckState, connection: string) {
        if (!dialog.open) return;
        put('#gameSummary', [connection, s.gameState, format(s.fps, ' FPS')].filter(Boolean).join(' • '));
        for (const [, key, unit, decimals] of instruments) put('#detail-' + key, instrumentValue(key, unit, decimals));
        if ($('#gaugeNumber')) draw();
    }

    // The settings dialog belongs to connection.js. Never replace its focus or input on a sample.
    function modal(title: string, markup: string) {
        window.deckAccessibility?.beginDialog(dialog);
        dialog.innerHTML = `<div class="row"><h2 id="dialogTitle"></h2><button class="push">Done</button></div>${markup}`;
        put('#dialogTitle', title);
        dialog.querySelector<HTMLButtonElement>('button')!.onclick = () => dialog.close();
        window.deckAccessibility.openDialog(dialog);
        refresh();
    }

    function game() {
        if (!paired) return options();
        modal('Game connection', '<p id="gameSummary"></p><button id="settingsLink">Connection &amp; actions</button>');
        $('#settingsLink').onclick = () => options();
    }

    function showInstruments() {
        modal(
            'Flight instruments',
            instruments
                .map(([label, key]) => `<p class="row">${label} <b class="push" id="detail-${key}"></b></p>`)
                .join(''),
        );
    }

    function gauge(index: number) {
        selected = index;
        history.length = 0;
        modal(
            'Gauge',
            `<div id="gaugeNumber" class="big"></div>
        <canvas id="trace" width="560" height="220" aria-hidden="true"></canvas>
        <p id="gaugeContext"></p>
        <select aria-label="Gauge style">${['Number', 'Bar', 'Ring', 'Graph', 'Tape']
            .map((name) => `<option ${name === style ? 'selected' : ''}>${name}</option>`)
            .join('')}</select>`,
        );
        dialog.querySelector<HTMLSelectElement>('select')!.onchange = (event) => {
            style = (event.currentTarget as HTMLSelectElement).value;
            draw();
        };
    }

    // Only a bounded series of real samples is retained, never a synthetic waveform.
    function draw() {
        const { value, name, warning, color } = metric(selected);
        put('#dialogTitle', name);
        put('#gaugeNumber', warning + format(value, '%'));
        put(
            '#gaugeContext',
            selected === 4
                ? 'Output ' + format(snapshot.boostOutput, '%') + ' • Reserve ' + format(snapshot.boostReserve, '%')
                : style === 'Graph'
                  ? 'Recent samples • 0–100%'
                  : 'Low ≤ 30% • Critical ≤ 15%',
        );
        const canvas = $('#trace');
        canvas.hidden = value === null || style === 'Number';
        if (value === null || canvas.hidden) return;
        const context = canvas.getContext('2d');
        if (!context) return;
        context.clearRect(0, 0, 560, 220);
        context.strokeStyle = color;
        context.fillStyle = color;
        context.lineWidth = 4;
        if (style === 'Ring') {
            context.lineWidth = 22;
            for (const [ink, amount] of [
                ['#263744', 100],
                [color, value],
            ] satisfies [string, number][]) {
                context.strokeStyle = ink;
                context.beginPath();
                context.arc(280, 110, 92, -Math.PI / 2, (amount / 50) * Math.PI - Math.PI / 2);
                context.stroke();
            }
        } else if (style === 'Bar') {
            context.fillStyle = '#263744';
            context.fillRect(10, 88, 540, 44);
            context.fillStyle = color;
            context.fillRect(10, 88, value * 5.4, 44);
        } else if (style === 'Graph') {
            context.strokeStyle = '#263744';
            context.strokeRect(10, 10, 540, 200);
            context.strokeStyle = color;
            context.beginPath();
            history.forEach((sample, i) => context.lineTo(10 + (i * 540) / 63, 210 - 2 * sample));
            context.stroke();
        } else {
            context.font = '22px monospace';
            context.textAlign = 'center';
            for (let i = 0; i <= 100; i += 2) {
                const x = 30 + 5 * i;
                context.fillRect(x, 90, 2, i % 10 ? 18 : 38);
                if (i % 20 === 0) context.fillText(String(i), x, 160);
            }
            context.fillStyle = 'white';
            context.fillRect(27 + 5 * value, 58, 6, 72);
        }
    }

    function update(next: DeckState) {
        const previous = metric(selected).name;
        const ship = snapshot.ship;
        snapshot = paired && next?.connected ? next : {};
        window.deckFlightTools?.update(snapshot);
        const { name, value } = metric(selected);
        if (ship !== snapshot.ship || value === null || name !== previous || !dialog.open || !$('#trace')) {
            history.length = 0;
        } else {
            history.push(value);
            if (history.length > 64) history.shift();
        }
        refresh();
    }

    function toast(message: string) {
        clearTimeout(timer);
        $('output').textContent = message;
        timer = setTimeout(() => {
            $('output').textContent = '';
        }, 3000);
    }

    // Reflect network changes immediately instead of waiting for the next poll to fail.
    window.addEventListener('online', refresh);
    window.addEventListener('offline', refresh);

    function initializeLayouts(remembered: () => boolean) {
        deckWidgets.init({
            paths,
            icon,
            meters,
            keys,
            modes,
            vitals,
            readings,
            surroundings,
            powerGroups,
            panelLamps,
            lamps,
            instruments,
            gauge,
            showInstruments,
            available,
            format,
        });
        deckLayouts.init({
            icon,
            icons: Object.keys(paths),
            snapshot: () => snapshot,
            page: () => page,
            remembered,
            render,
            toast,
        });
    }

    Object.assign(window, { render, update, game, toast, initializeLayouts });
})();