'use strict';
// Layout tiles are passive DOM views. The editor and the live dashboard own all interaction.
function createWidgets() {
    let ui: WidgetUi;
    const definitions = new Map<string, WidgetDefinition>();
    const actions = new Map<string, ActionDefinition>();
    const nodes = new WeakMap<HTMLButtonElement, WidgetNodes>();
    const colors = ['#54e3da', '#62baff', '#bc9aff', '#ffb354', '#ff808a'];
    const missing = '—';
    const text = (el: Node, value: unknown) => {
        const label = String(value ?? '').trim() || missing;
        if (el.textContent !== label) el.textContent = label;
    };
    const descriptor = (
        key: string,
        label: string,
        icon: string,
        width = 1,
        kind: DeckTile['kind'] = 'widget',
    ): DeckTile => ({
        kind,
        key,
        label: label.slice(0, 32),
        icon,
        width,
        color: 0,
    });
    const number =
        (unit = '', decimals = 0) =>
        (value: unknown) =>
            ui.format(value, unit, decimals);
    const toggle = (off: string, on: string) => (value: unknown) => (value == null ? missing : value ? on : off);

    function init(source: WidgetUi) {
        ui = source;
        function widget(
            key: string,
            label: string,
            icon: string,
            display: WidgetDisplay = (v) => v,
            width = 1,
            flags: Partial<WidgetDefinition> = {},
        ) {
            definitions.set(key, { tile: descriptor(key, label, icon, width), display, ...flags });
        }
        widget('status', 'Ship status', 'wave', undefined, 3);
        for (const [i, [label, key, unit, decimals]] of ui.instruments.entries()) {
            const display =
                key === 'heading'
                    ? (value: unknown) =>
                          typeof value === 'number' && Number.isFinite(value)
                              ? String(((Math.round(value) % 360) + 360) % 360).padStart(3, '0') + '°'
                              : missing
                    : number(unit, decimals);
            widget(key, label, ['gauge', 'map', 'flight', 'gravity', 'wave', 'thermo'][i], display, 1, {
                instrument: true,
            });
        }
        for (const [label, icon, key, ink] of [...ui.meters, ...ui.vitals]) {
            widget(key, label, icon, number('%'), 1, {
                ink,
                gauge: ui.meters.findIndex((entry) => entry[2] === key),
            });
        }
        widget('boostOutput', 'Boost output', 'boost', number('%'));
        for (const [i, [label, key, unit, decimals]] of [...ui.readings, ...ui.surroundings].entries()) {
            widget(key, label, ['heart', 'thermo', 'gravity', 'wave', 'thermo', 'hazard'][i], number(unit, decimals));
        }
        for (const [label, key, icon = 'bolt'] of ui.powerGroups) widget(key, label, icon, toggle('Off', 'On'));
        for (const [label, key] of ui.panelLamps)
            widget(
                key,
                label + ' lamp',
                'hazard',
                (v) =>
                    (({ ok: 'Normal', off: 'Off', minor: 'Minor', major: 'Major' }) as Record<string, string>)[
                        String(v)
                    ],
                1,
                { lamp: true },
            );
        for (const [label, key, icon = 'hazard'] of ui.lamps) widget(key, label, icon, toggle('Clear', 'Alert'), 1, { lamp: true });
        for (const [label, icon, , key] of ui.modes) widget(key!, label, icon);
        for (const key of [
            'ship',
            'location',
            'mission',
            'pilot',
            'gameState',
            'locomotion',
            'seat',
            'crewRole',
            'jurisdiction',
        ]) {
            const [label, icon] = {
                ship: ['Ship', 'flight'],
                location: ['Location', 'map'],
                mission: ['Tracked contract', 'mission'],
                pilot: ['Pilot', 'pilot'],
                gameState: ['Game', 'wave'],
                locomotion: ['Movement', 'pilot'],
                seat: ['Seat', 'seat'],
                crewRole: ['Crew role', 'seat'],
                jurisdiction: ['Jurisdiction', 'law'],
            }[
                key as
                    | 'ship'
                    | 'location'
                    | 'mission'
                    | 'pilot'
                    | 'gameState'
                    | 'locomotion'
                    | 'seat'
                    | 'crewRole'
                    | 'jurisdiction'
            ];
            widget(key, label, icon, undefined, 2);
        }
        widget('uec', 'Wallet', 'wallet', number(' UEC'), 2);
        widget('crimeStat', 'CrimeStat', 'law', number(''));
        widget('fps', 'Frame rate', 'wave', number(' FPS'));
        widget('armistice', 'Armistice', 'law', toggle('Outside', 'Inside'));
        widget('intoxication', 'Intoxication', 'pill', (v) =>
            typeof v === 'number' && Number.isInteger(v)
                ? ['Sober', 'Mildly intoxicated', 'Intoxicated', 'Overdosed'][v]
                : missing,
        );
        widget('breathable', 'Air', 'lungs', toggle('Helmet needed', 'Breathable'));
        widget('objectives', 'Objectives', 'mission', (_, s) => ui.format(s?.completed) + ' / ' + ui.format(s?.total));
        widget('secondsLeft', 'Time remaining', 'mission', (seconds) => {
            if (!(typeof seconds === 'number' && Number.isFinite(seconds))) return missing;
            const t = Math.max(0, Math.floor(seconds));
            return [Math.floor(t / 3600), Math.floor(t / 60) % 60, t % 60]
                .map((n) => String(n).padStart(2, '0'))
                .join(':');
        });
        for (const [label, icon, key, state, off, on] of [
            ...ui.keys,
            ...ui.modes,
            ['Request landing', 'tower', 'v_atc_request'],
            ['Door locks', 'lock', 'v_toggle_all_doorlocks'],
            ['Loading area', 'cargo', 'v_atc_loading_area_request'],
            ['Mining mode', 'mine', 'v_set_mining_mode'],
            ['Laser type', 'swap', 'v_toggle_mining_laser_type'],
            ['Salvage mode', 'magnet', 'v_set_salvage_mode'],
            ['Toggle gimbal', 'gimbal', 'v_salvage_toggle_gimbal_mode'],
            ['Reset gimbal', 'gimbal', 'v_salvage_reset_gimbal'],
            ['Focus all', 'focus', 'v_salvage_focus_all_heads'],
            ['Focus left', 'focus', 'v_salvage_focus_left'],
            ['Focus right', 'focus', 'v_salvage_focus_right'],
            ['Helmet', 'helmet', 'toggleEquipHelmet'],
            ['Flashlight', 'lights', 'toggle_flashlight'],
            ['Shield power', 'shield', 'v_power_toggle_shields', 'powerShieldGenerators', 'Off', 'On'],
            ['Weapon power', 'weapon', 'v_power_toggle_weapons', 'powerWeapons', 'Off', 'On'],
            ...[1, 2, 3].map((i) => ['Consumable ' + i, 'flask', 'v_mining_use_consumable' + i]),
        ]) {
            actions.set(key, {
                tile: descriptor(key, label, icon, 1, 'action'),
                state: state as keyof DeckState | undefined,
                off,
                on,
            });
        }
    }

    // A quiet seat or offline snapshot still has the complete widget and template library.
    function catalog(snapshot: DeckState = {}): DeckTile[] {
        const items = [...definitions.values(), ...actions.values()].map((entry) => ({ ...entry.tile }));
        for (const key of new Set(snapshot?.actions || [])) {
            if (!actions.has(key) && /^[A-Za-z0-9_.:-]{1,128}$/.test(key))
                items.push(descriptor(key, window.delvionicsCustom?.suggest(key) || key, 'star', 1, 'action'));
        }
        return items;
    }

    // Template actions are never executed on load. Missing entries remain visible and disabled.
    const presets = [
        [
            'Flight',
            'flight',
            'speed heading altitude radarAltitude verticalSpeed density status v_toggle_landing_system v_lights v_vtol_toggle v_toggle_all_doors v_invoke_ping boostReserve v_master_mode_cycle:2 v_operator_mode_cycle_forward:2 v_set_quantum_mode:2',
        ],
        [
            'Systems',
            'system',
            'hit proximity missile shields hull fuel quantumFuel boostReserve powerPlants powerEngines powerWeapons powerCoolers powerLifeSupport powerGravity powerSensors powerShieldGenerators powerShieldEmitters powerLamp weaponsLamp thrustersLamp shieldsLamp coolingLamp quantumLamp radarLamp',
        ],
        [
            'Navigation',
            'map',
            'location:3 heading speed altitude quantumFuel:3 v_master_mode_cycle v_operator_mode_cycle_forward v_set_quantum_mode',
        ],
        ['Mission', 'mission', 'mission:3 objectives secondsLeft:2 location:3'],
        [
            'Player',
            'pilot',
            'pilot:2 crimeStat uec:3 locomotion seat crewRole jurisdiction:2 armistice health oxygen hunger thirst heartRate bodyTemperature intoxication breathable:2 gravity pressure outsideTemperature radiation gameState fps',
        ],
        ['Custom', 'star', ''],
        [
            'Landing',
            'gear',
            'radarAltitude verticalSpeed speed v_atc_request:3 v_toggle_landing_system v_vtol_toggle v_lights v_toggle_all_doors v_toggle_all_doorlocks heading altitude density shields',
        ],
        [
            'Combat',
            'cross',
            'shields hull boostReserve hit proximity missile v_invoke_ping v_power_toggle_shields v_power_toggle_weapons v_master_mode_cycle v_operator_mode_cycle_forward speed',
        ],
        [
            'Mining',
            'hull',
            'speed heading radarAltitude v_set_mining_mode v_toggle_mining_laser_type v_invoke_ping v_mining_use_consumable1 v_mining_use_consumable2 v_mining_use_consumable3',
        ],
        [
            'Salvage',
            'qt',
            'speed heading radarAltitude v_set_salvage_mode v_salvage_toggle_gimbal_mode v_salvage_reset_gimbal v_salvage_focus_all_heads v_salvage_focus_left v_salvage_focus_right',
        ],
        [
            'Cargo',
            'hull',
            'location:3 mission:3 objectives secondsLeft:2 v_atc_loading_area_request v_toggle_all_doors v_toggle_all_doorlocks',
        ],
        [
            'On foot',
            'helmet',
            'health oxygen heartRate hunger thirst bodyTemperature breathable toggleEquipHelmet toggle_flashlight location:3',
        ],
    ];

    function templates(): DeckPage[] {
        return presets.map(([name, icon, list]) => {
            // Copy custom shortcuts instead of modifying the old per-browser Custom tab.
            const tiles = !list
                ? (window.delvionicsCustom?.buttons || []).map((t) =>
                      descriptor(t.action, t.label, t.icon, 1, 'action'),
                  )
                : list.split(' ').map((token) => {
                      const [key, width] = token.split(':');
                      const item = (definitions.get(key) || actions.get(key))!.tile;
                      return { ...item, width: width ? Number(width) : item.width };
                  });
            return { name, icon, tiles };
        });
    }

    function create(tile: DeckTile, editing: boolean) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'dw-tile';
        const half = tile.height === 0.5;
        button.classList.toggle('dw-half', half);
        button.style.gridRow = 'span ' + (half ? 1 : 2);
        button.style.gridColumn = 'span ' + tile.width;
        button.style.setProperty('--accent', colors[tile.color] || colors[0]);
        // Never pass imported names, icon paths, ids, or readings into HTML.
        const glyph = ui.icon(Object.hasOwn(ui.paths, tile.icon) ? tile.icon : 'star');
        const refs: WidgetNodes = {};
        if (tile.kind === 'action') {
            button.classList.add('dw-action');
            button.innerHTML = glyph + '<strong></strong><small></small>';
            text(button.querySelector<HTMLElement>('strong')!, tile.label);
            refs.value = button.querySelector<HTMLElement>('small')!;
            button.disabled = !editing;
            button.title = tile.key;
        } else if (tile.key === 'status') {
            button.classList.add('dw-stats');
            button.style.gridRow = 'span ' + (half ? 2 : 4);
            button.innerHTML = '<small></small>';
            text(button.firstChild!, tile.label);
            refs.rows = ui.meters.map(([label, icon, key], index) => {
                const row = document.createElement('span');
                row.className = 'dw-row';
                row.dataset.dwMeter = String(index);
                row.innerHTML = ui.icon(icon) + '<span></span><b></b><i></i>';
                text(row.querySelector<HTMLElement>('span')!, label);
                button.append(row);
                return {
                    key,
                    name: row.querySelector<HTMLElement>('span')!,
                    value: row.querySelector<HTMLElement>('b')!,
                    bar: row,
                };
            });
        } else {
            button.classList.add('dw-data');
            button.innerHTML = '<small></small><b></b>';
            refs.name = button.querySelector<HTMLElement>('small')!;
            refs.value = button.querySelector<HTMLElement>('b')!;
            text(refs.name, tile.label);
            if (definitions.get(tile.key)?.ink) {
                refs.bar = document.createElement('span');
                refs.bar.className = 'dw-bar';
                refs.bar.innerHTML = '<i></i>';
                button.append(refs.bar);
            }
        }
        nodes.set(button, refs);
        return button;
    }

    // Only change data and state; preserve focus, drag handles and the editor's selection.
    function meter(refs: MeterNodes, key: string, s: DeckState, customLabel = '', accent = '') {
        const def = definitions.get(key)!;
        const spool =
            key === 'boostReserve' &&
            typeof s.boostOutput === 'number' &&
            Number.isFinite(s.boostOutput) &&
            s.boostOutput < 100;
        const raw = spool ? s.boostOutput : s[key as keyof DeckState];
        const value = typeof raw === 'number' && Number.isFinite(raw) ? Math.min(100, Math.max(0, raw)) : null;
        const warning = value == null || spool ? '' : value <= 15 ? 'CRIT ' : value <= 30 ? 'LOW ' : '';
        const color =
            value == null ? '#8199a9' : warning === 'CRIT ' ? '#ff6969' : warning ? '#ffb354' : accent || def.ink || '';
        text(refs.name, spool ? 'Boost output' : customLabel || def.tile.label);
        text(refs.value, warning + def.display(value, s));
        refs.bar.style.setProperty('--dw-ink', color);
        refs.bar.style.setProperty('--dw-fill', (value || 0) + '%');
        refs.value!.style.color = color;
    }

    function update(button: HTMLButtonElement, tile: DeckTile, snapshot: DeckState, editing: boolean) {
        const refs = nodes.get(button);
        if (!refs) return;
        const s = snapshot || {};
        if (tile.kind === 'action') {
            const def = actions.get(tile.key);
            const value = def?.state ? s[def.state] : undefined;
            const allowed = ui.available(tile.key);
            button.disabled = !editing && !allowed;
            button.classList.toggle('dw-on', value === true);
            window.deckAccessibility?.toggle(button, def?.state ? value : null);
            text(
                refs.value!,
                !allowed ? 'Unavailable' : !def?.state ? 'Tap' : def.off ? toggle(def.off, def.on || '')(value) : value,
            );
            return;
        }
        if (refs.rows) {
            for (const row of refs.rows) meter(row, row.key, s);
            return;
        }
        const def = definitions.get(tile.key);
        const accent = tile.color ? colors[tile.color] : '';
        if (refs.bar) {
            meter(refs as MeterNodes, tile.key, s, tile.label, accent);
            return;
        }
        const raw = s[tile.key as keyof DeckState];
        const value = def?.display(raw, s);
        text(refs.value!, value);
        refs.value!.classList.toggle('dw-long', (refs.value!.textContent || '').length > 11);
        refs.value!.style.color =
            def?.lamp && (raw === true || raw === 'major' || raw === 'minor')
                ? raw === 'minor'
                    ? '#ffb354'
                    : '#ff808a'
                : accent;
    }

    function activate(tile: DeckTile, event?: MouseEvent) {
        if (tile.kind === 'action') {
            if (ui.available(tile.key)) window.sendAction(tile.key);
            return;
        }
        if (tile.key === 'status') {
            const index = (event?.target as Element | null)?.closest<HTMLElement>('[data-dw-meter]')?.dataset.dwMeter;
            ui.gauge(Number(index || 0));
            return;
        }
        const def = definitions.get(tile.key);
        if (def?.instrument) ui.showInstruments();
        else if (def?.gauge != null && def.gauge >= 0) ui.gauge(def.gauge);
        else if (event?.currentTarget)
            window.toast?.(
                tile.label + ' • ' + (event.currentTarget as HTMLElement).querySelector<HTMLElement>('b')?.textContent,
            );
    }

    // Keep reading order on phones. Only dock status beside an intact instrument block.
    return {
        alignFlight(grid: HTMLElement, tiles: DeckTile[]) {
            grid.classList.toggle(
                'dw-flight',
                tiles[6]?.key === 'status' &&
                    tiles[6].width === 3 &&
                    tiles.slice(0, 7).every((t) => (t.height ?? 1) === 1) &&
                    tiles
                        .slice(0, 6)
                        .every((t) => t.kind === 'widget' && t.width === 1 && definitions.get(t.key)?.instrument),
            );
        },
        init,
        catalog,
        templates,
        create,
        update,
        activate,
        defaults: (): DeckLayout => ({ version: 1, pages: templates().slice(0, 6) }),
    };
}
window.deckWidgets = createWidgets();