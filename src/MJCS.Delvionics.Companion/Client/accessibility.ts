// Shared accessibility behavior. No network, storage or game actions.
function createAccessibility() {
    'use strict';
    const selector = 'button,input,select,textarea,a[href],[tabindex]';
    const visible = (el: Element | null): el is HTMLElement =>
        el instanceof HTMLElement &&
        !('disabled' in el && el.disabled) &&
        !el.closest('[inert]') &&
        el.getClientRects().length > 0;
    const controls = (root: Document | HTMLElement): HTMLElement[] =>
        [...root.querySelectorAll<HTMLElement>(selector)].filter((el) => visible(el) && el.tabIndex >= 0);
    const dialogs = new WeakMap<
        HTMLDialogElement,
        { opener: FocusSnapshot | null | undefined; focus: FocusSnapshot | null }
    >();
    let activeSheet: { panel: HTMLElement; opener: FocusSnapshot | null } | null = null;
    let lastConnection: string | undefined,
        lastWarnings: string | undefined,
        timer: ReturnType<typeof setTimeout> | undefined;
    const pending = new Set<string>();
    const status = document.createElement('div');
    status.id = 'accessibility-status';
    status.className = 'sr-only';
    status.setAttribute('role', 'status');
    status.setAttribute('aria-live', 'polite');
    status.setAttribute('aria-atomic', 'true');
    document.body.append(status);

    function capture(root: Document | HTMLElement = document): FocusSnapshot | null {
        const el = document.activeElement as HTMLElement | null;
        if (!el || el === document.body || !root.contains(el)) return null;
        return {
            el,
            id: el.id,
            tag: el.tagName,
            label: el.getAttribute('aria-label'),
            text: el.textContent,
            data: { ...el.dataset },
            index: controls(root).indexOf(el),
        };
    }
    function restore(saved: FocusSnapshot | null | undefined, root: Document | HTMLElement = document) {
        if (!saved) return false;
        const scope = document.querySelector('dialog[open]') || activeSheet?.panel;
        const candidates = controls(root);
        const allowed = (el: HTMLElement) => visible(el) && (!scope || scope.contains(el));
        let next: HTMLElement | null | undefined = allowed(saved.el) && saved.el.isConnected ? saved.el : null;
        if (!next && saved.id) next = candidates.find((el) => el.id === saved.id && allowed(el));
        const keys = ['pos', 'action', 'index', 'move'].filter((key) => Object.hasOwn(saved.data, key));
        if (!next && keys.length)
            next = candidates.find(
                (el) =>
                    allowed(el) && el.tagName === saved.tag && keys.every((key) => el.dataset[key] === saved.data[key]),
            );
        if (!next)
            next = candidates.find(
                (el) =>
                    allowed(el) &&
                    el.tagName === saved.tag &&
                    (saved.label ? el.getAttribute('aria-label') === saved.label : el.textContent === saved.text) &&
                    ['pos', 'action', 'index', 'move'].every(
                        (key) => !Object.hasOwn(saved.data, key) || el.dataset[key] === saved.data[key],
                    ),
            );
        if (!next && root !== document) next = candidates[Math.max(0, Math.min(saved.index, candidates.length - 1))];
        if (!next || !allowed(next)) return false;
        next.focus({ preventScroll: true });
        return document.activeElement === next;
    }
    function fallback() {
        const el = document.querySelector<HTMLElement>('nav .active') || document.querySelector<HTMLElement>('main h1');
        if (el) {
            if (el.tagName === 'H1') el.tabIndex = -1;
            el.focus({ preventScroll: true });
        }
    }
    function beginDialog(dialog: HTMLDialogElement) {
        const previous = dialogs.get(dialog);
        dialogs.set(dialog, {
            opener: dialog.open ? previous?.opener : capture(),
            focus: dialog.open ? capture(dialog) : null,
        });
        if (!dialog.dataset.accessibleClose) {
            dialog.dataset.accessibleClose = 'true';
            dialog.addEventListener('close', () => {
                const saved = dialogs.get(dialog)?.opener;
                dialogs.delete(dialog);
                queueMicrotask(() => {
                    if (!document.querySelector('dialog[open]') && !restore(saved)) fallback();
                });
            });
        }
    }
    function openDialog(dialog: HTMLDialogElement) {
        const heading = dialog.querySelector('h2');
        if (heading) {
            heading.id = 'dialogTitle';
            dialog.setAttribute('aria-labelledby', heading.id);
        }
        dialog.setAttribute('aria-modal', 'true');
        if (!dialog.open) dialog.showModal();
        if (!restore(dialogs.get(dialog)?.focus, dialog))
            (
                dialog.querySelector<HTMLElement>('input:not([hidden]):not([disabled]),select:not([disabled])') ||
                controls(dialog)[0] ||
                dialog
            ).focus();
    }
    function choices(root: HTMLElement) {
        const groups = new Set(
            [...root.querySelectorAll<HTMLButtonElement>('button.chosen')].map((el) => el.parentElement!),
        );
        for (const group of groups) {
            group.setAttribute('role', 'group');
            const title = group.previousElementSibling;
            if (title?.matches('label,h2')) group.setAttribute('aria-label', title.textContent || '');
            for (const button of group.children)
                if (button.tagName === 'BUTTON')
                    button.setAttribute('aria-pressed', String(button.classList.contains('chosen')));
        }
    }
    function toggle(button: HTMLElement | null, value: unknown) {
        if (!button) return;
        if (typeof value === 'boolean') button.setAttribute('aria-pressed', String(value));
        else button.removeAttribute('aria-pressed');
    }
    function announce(message: string) {
        if (!message) return;
        pending.add(message);
        clearTimeout(timer);
        timer = setTimeout(() => {
            status.textContent = [...pending].join('. ');
            pending.clear();
        }, 150);
    }
    function connection(value: string) {
        if (lastConnection !== undefined && value !== lastConnection) announce('Connection: ' + value);
        lastConnection = value;
    }
    function warnings(sample: DeckState) {
        if (!sample?.connected) {
            lastWarnings = undefined;
            return;
        }
        const alerts = [];
        for (const [key, name] of [
            ['hit', 'Impact'],
            ['proximity', 'Proximity alert'],
            ['missile', 'Missile warning'],
        ] satisfies [BooleanKey, string][])
            if (sample[key] === true) alerts.push(name);
        for (const [key, name] of [
            ['fuel', 'Fuel'],
            ['quantumFuel', 'Quantum fuel'],
            ['hull', 'Hull'],
            ['shields', 'Shields'],
        ] satisfies [NumericKey, string][])
            if (typeof sample[key] === 'number' && Number.isFinite(sample[key]) && sample[key] <= 30)
                alerts.push(name + (sample[key] <= 15 ? ' critical' : ' low'));
        for (const [key, name] of [
            ['powerLamp', 'Power'],
            ['weaponsLamp', 'Weapons'],
            ['shieldsLamp', 'Shields'],
        ] satisfies [StringKey, string][])
            if (sample[key] === 'major' || sample[key] === 'minor') alerts.push(name + ' ' + sample[key] + ' fault');
        const value = alerts.join('. ');
        if (value !== lastWarnings) {
            if (value) announce(value);
            else if (lastWarnings) announce('Warnings cleared');
        }
        lastWarnings = value;
    }
    function sheet(panel: HTMLElement | null, opened: boolean) {
        const mobile = matchMedia('(max-width: 760px)').matches;
        if (opened && mobile && panel) {
            const first = !activeSheet;
            if (first) activeSheet = { panel, opener: capture() };
            else activeSheet!.panel = panel;
            panel.setAttribute('role', 'dialog');
            panel.setAttribute('aria-modal', 'true');
            panel.setAttribute('aria-label', panel.querySelector('h2')?.textContent || 'Edit tile');
            for (const area of document.querySelectorAll<HTMLElement>('header,nav,.ed-title,.ed-body > div'))
                area.inert = true;
            if (first || !panel.contains(document.activeElement)) controls(panel)[0]?.focus();
        } else {
            panel?.removeAttribute('role');
            panel?.removeAttribute('aria-modal');
            panel?.removeAttribute('aria-label');
            if (activeSheet) {
                const saved = activeSheet.opener;
                activeSheet = null;
                for (const area of document.querySelectorAll<HTMLElement>('header,nav,.ed-title,.ed-body > div'))
                    area.inert = false;
                if (!restore(saved)) fallback();
            }
        }
    }
    document.addEventListener('keydown', (event) => {
        if (event.key !== 'Tab' || !activeSheet || document.querySelector('dialog[open]')) return;
        const items = controls(activeSheet.panel),
            at = items.indexOf(document.activeElement as HTMLElement);
        if (!items.length) return;
        if ((event.shiftKey && at <= 0) || (!event.shiftKey && at === items.length - 1)) {
            event.preventDefault();
            items[event.shiftKey ? items.length - 1 : 0].focus();
        }
    });
    matchMedia('(max-width: 760px)').addEventListener('change', () => {
        const panel = document.querySelector<HTMLElement>('.ed-panel');
        if (panel) sheet(panel, panel.classList.contains('open'));
    });
    return { capture, restore, beginDialog, openDialog, choices, toggle, announce, connection, warnings, sheet };
}
window.deckAccessibility = createAccessibility();