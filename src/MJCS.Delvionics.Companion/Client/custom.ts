'use strict';
// Custom tab layout: an ordered list of { action, label, icon } saved in this browser's local storage.
// Only the operator's own button choices are stored. No telemetry, token or credential is written.
// Each button sends one tap of an action the game currently advertises. There are no holds or macros.
class CustomButtons {
    private readonly KEY = 'delvionics.custom';
    private readonly LEGACY_KEY = 'stardeck.custom';
    readonly LIMIT = 48;
    readonly ICONS = [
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
        // Tabler Icons additions for ship systems, mining and salvage.
        'tower',
        'cargo',
        'mine',
        'flask',
        'swap',
        'magnet',
        'focus',
        'gimbal',
        'weapon',
        'shield',
        'lock',
        'missile',
        'radar',
        'cooler',
        'engine',
        'sensor',
    ];
    // Game action ids are short identifiers. Anything else is dropped on load.
    private readonly ACTION = /^[A-Za-z0-9_.-]{1,100}$/;
    private items: CustomButton[] = this.load();

    // Labels are display text, assigned with textContent. Still keep them short and free of control characters.
    private clean(label: unknown, action: string) {
        const text = String(label ?? '')
            .replace(/[\u0000-\u001f\u007f-\u009f\u200b-\u200f\u202a-\u202e\u2066-\u2069]/g, '')
            .trim()
            .slice(0, 24);
        return text || this.suggest(action);
    }

    // A readable default from an id such as "v_toggle_helmet" -> "Toggle helmet".
    suggest(action: string) {
        const words = String(action)
            .replace(/^[a-z]{1,3}_/, '')
            .replace(/[_.-]+/g, ' ')
            .trim();
        const text = words ? words[0].toUpperCase() + words.slice(1) : String(action);
        return text.slice(0, 24);
    }

    private valid(item: unknown): item is CustomButton {
        return (
            typeof item === 'object' &&
            item !== null &&
            'action' in item &&
            typeof item.action === 'string' &&
            this.ACTION.test(item.action)
        );
    }

    private load(): CustomButton[] {
        try {
            const saved = localStorage.getItem(this.KEY);
            const parsed = JSON.parse(saved ?? localStorage.getItem(this.LEGACY_KEY) ?? '[]');
            if (!Array.isArray(parsed)) return [];
            const restored = parsed
                .filter((item: unknown) => this.valid(item))
                .slice(0, this.LIMIT)
                .map((item) => ({
                    action: item.action,
                    label: this.clean(item.label, item.action),
                    icon: this.ICONS.includes(item.icon) ? item.icon : 'star',
                }));
            if (saved === null) {
                try {
                    localStorage.setItem(this.KEY, JSON.stringify(restored));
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
    private save() {
        try {
            localStorage.setItem(this.KEY, JSON.stringify(this.items));
            return true;
        } catch {
            return false;
        }
    }

    add(action: string, label: string, icon: string) {
        if (!this.ACTION.test(String(action))) throw new Error('invalid action');
        if (this.items.length >= this.LIMIT) throw new Error('limit');
        this.items = [
            ...this.items,
            { action, label: this.clean(label, action), icon: this.ICONS.includes(icon) ? icon : 'star' },
        ];
        return this.save();
    }

    remove(index: number) {
        if (!Number.isInteger(index) || index < 0 || index >= this.items.length) return this.save();
        this.items = this.items.filter((_, i) => i !== index);
        return this.save();
    }

    move(index: number, offset: number) {
        const target = index + offset;
        if (
            !Number.isInteger(index) ||
            index < 0 ||
            index >= this.items.length ||
            target < 0 ||
            target >= this.items.length
        )
            return this.save();
        const next = [...this.items];
        [next[index], next[target]] = [next[target], next[index]];
        this.items = next;
        return this.save();
    }

    rename(index: number, label: string) {
        if (!Number.isInteger(index) || index < 0 || index >= this.items.length) return this.save();
        this.items = this.items.map((item, i) =>
            i === index ? { ...item, label: this.clean(label, item.action) } : item,
        );
        return this.save();
    }

    get buttons(): CustomButton[] {
        return this.items.map((item) => ({ ...item }));
    }
}
window.delvionicsCustom = new CustomButtons();