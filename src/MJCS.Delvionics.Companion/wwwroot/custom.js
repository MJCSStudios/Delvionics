'use strict';
// Custom tab layout: an ordered list of { action, label, icon } saved in this browser's local storage.
// Only the operator's own button choices are stored. No telemetry, token or credential is written.
// Each button sends one tap of an action the game currently advertises. There are no holds or macros.
(() => {
    const KEY = 'delvionics.custom';
    // Compatibility with layouts created before the product rename.
    const LEGACY_KEY = 'stardeck.custom';
    const LIMIT = 48;
    const ICONS = [
        'star',
        'helmet',
        'emote',
        'wave',
        'lights',
        'door',
        'gear',
        'ping',
        'cross',
        'flight',
        'qt',
        'system',
        'pilot',
        'map',
        'medical',
        'heart',
        'lungs',
        'food',
        'drop',
        'thermo',
        'hazard',
        'gravity',
        'gauge',
        'wallet',
        'law',
        'seat',
        'pill',
        'bolt',
    ];
    // Game action ids are short identifiers. Anything else is dropped on load.
    const ACTION = /^[A-Za-z0-9_.-]{1,100}$/;
    let buttons = load();

    // Labels are display text, assigned with textContent. Still keep them short and free of control characters.
    function clean(label, action) {
        const text = String(label ?? '')
            .replace(/[\u0000-\u001f\u007f-\u009f\u200b-\u200f\u202a-\u202e\u2066-\u2069]/g, '')
            .trim()
            .slice(0, 24);
        return text || suggest(action);
    }

    // A readable default from an id such as "v_toggle_helmet" -> "Toggle helmet".
    function suggest(action) {
        const words = String(action)
            .replace(/^[a-z]{1,3}_/, '')
            .replace(/[_.-]+/g, ' ')
            .trim();
        const text = words ? words[0].toUpperCase() + words.slice(1) : String(action);
        return text.slice(0, 24);
    }

    function valid(item) {
        return item && typeof item.action === 'string' && ACTION.test(item.action);
    }

    function load() {
        try {
            const saved = localStorage.getItem(KEY);
            const parsed = JSON.parse(saved ?? localStorage.getItem(LEGACY_KEY) ?? '[]');
            if (!Array.isArray(parsed)) return [];
            const restored = parsed
                .filter(valid)
                .slice(0, LIMIT)
                .map((item) => ({
                    action: item.action,
                    label: clean(item.label, item.action),
                    icon: ICONS.includes(item.icon) ? item.icon : 'star',
                }));
            if (saved === null) {
                try {
                    localStorage.setItem(KEY, JSON.stringify(restored));
                } catch {
                    /* The restored layout still works in memory. */
                }
            }
            return restored;
        } catch {
            return [];
        }
    }

    // Returns false when storage is blocked. The layout still applies until the page closes.
    function save() {
        try {
            localStorage.setItem(KEY, JSON.stringify(buttons));
            return true;
        } catch {
            return false;
        }
    }

    function add(action, label, icon) {
        if (!ACTION.test(String(action))) throw new Error('invalid action');
        if (buttons.length >= LIMIT) throw new Error('limit');
        buttons = [...buttons, { action, label: clean(label, action), icon: ICONS.includes(icon) ? icon : 'star' }];
        return save();
    }

    function remove(index) {
        if (!Number.isInteger(index) || index < 0 || index >= buttons.length) return save();
        buttons = buttons.filter((_, i) => i !== index);
        return save();
    }

    function move(index, offset) {
        const target = index + offset;
        if (!Number.isInteger(index) || index < 0 || index >= buttons.length || target < 0 || target >= buttons.length)
            return save();
        const next = [...buttons];
        [next[index], next[target]] = [next[target], next[index]];
        buttons = next;
        return save();
    }

    function rename(index, label) {
        if (!Number.isInteger(index) || index < 0 || index >= buttons.length) return save();
        buttons = buttons.map((item, i) => (i === index ? { ...item, label: clean(label, item.action) } : item));
        return save();
    }

    window.delvionicsCustom = {
        ICONS,
        LIMIT,
        get buttons() {
            return buttons.map((item) => ({ ...item }));
        },
        add,
        remove,
        move,
        rename,
        suggest,
    };
})();