'use strict';
// Installable app shell, network state and the keep-screen-awake preference.
// This module stores only the wake preference. Flight tools and custom buttons store their own preferences.
// No telemetry, token or credential is stored.
function createApp() {
    const KEY = 'delvionics.keepAwake';
    // Read the previous preference once; all later writes use the current product name.
    const LEGACY_KEY = 'stardeck.keepAwake';
    const listeners = new Set<() => void>();
    const supported = typeof navigator.wakeLock?.request === 'function';
    let wanted = load();
    let sentinel: WakeLockSentinel | null = null;
    let requesting: Promise<void> | null = null;
    // off | active | waiting | released | unsupported | denied | error
    let wake: keyof typeof wakeText = 'off';
    // pending | ready | failed | unsupported
    let worker = 'pending';
    let installEvent: BeforeInstallPromptEvent | null = null;

    function load() {
        try {
            const saved = localStorage.getItem(KEY);
            if (saved !== null) return saved === '1';
            const previous = localStorage.getItem(LEGACY_KEY);
            if (previous !== null) {
                try {
                    localStorage.setItem(KEY, previous);
                } catch {
                    /* Keep the preference in memory when storage is read-only. */
                }
            }
            return previous === '1';
        } catch {
            return false;
        }
    }

    function save(value: boolean) {
        try {
            localStorage.setItem(KEY, value ? '1' : '0');
            return true;
        } catch {
            // Storage blocked: the setting still applies to this page until it closes.
            return false;
        }
    }

    function notify() {
        for (const listener of listeners) {
            try {
                listener();
            } catch {
                // A broken view must not stop the wake lock logic.
            }
        }
    }

    // Request at most one lock at a time. The browser releases it when the page is hidden.
    function acquire() {
        if (!wanted) return Promise.resolve();
        if (!supported) {
            wake = 'unsupported';
            notify();
            return Promise.resolve();
        }
        if (sentinel || requesting) return requesting || Promise.resolve();
        if (document.visibilityState !== 'visible') {
            wake = 'waiting';
            notify();
            return Promise.resolve();
        }
        requesting = (async () => {
            try {
                const lock = await navigator.wakeLock.request('screen');
                if (!wanted) {
                    // Turned off while the request was pending.
                    await lock.release().catch(() => {});
                    return;
                }
                sentinel = lock;
                wake = 'active';
                lock.addEventListener('release', () => {
                    if (sentinel !== lock) return;
                    sentinel = null;
                    // Hidden pages re-acquire on return. A visible release came from the system, for example battery saver.
                    wake = !wanted ? 'off' : document.visibilityState === 'visible' ? 'released' : 'waiting';
                    notify();
                });
            } catch (error) {
                wake =
                    error !== null && typeof error === 'object' && 'name' in error && error.name === 'NotAllowedError'
                        ? 'denied'
                        : 'error';
            } finally {
                requesting = null;
                notify();
            }
        })();
        return requesting;
    }

    async function release() {
        const lock = sentinel;
        sentinel = null;
        wake = 'off';
        if (lock) await lock.release().catch(() => {});
        notify();
    }

    async function setKeepAwake(on: boolean) {
        wanted = Boolean(on);
        const stored = save(wanted);
        if (wanted) await acquire();
        else await release();
        return stored;
    }

    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'visible' && wanted && !sentinel) acquire();
    });
    // After a system release, the next tap tries again once. Denials wait for the user to toggle.
    document.addEventListener('pointerdown', () => {
        if (wanted && !sentinel && wake === 'released') acquire();
    });

    const wakeText = {
        off: 'Screen sleeps normally.',
        active: 'Screen stays on while Delvionics is visible.',
        waiting: 'Resumes when Delvionics is visible again.',
        released: 'The device released the screen lock, for example in battery saver. Tap anywhere to try again.',
        unsupported: 'This browser cannot keep the screen awake. Adjust the device display timeout instead.',
        denied: 'The browser refused to keep the screen on (permission, battery saver or untrusted page). Screen sleeps normally.',
        error: 'Could not keep the screen awake. Screen sleeps normally.',
    };

    function standalone() {
        return matchMedia?.('(display-mode: standalone)').matches || navigator.standalone === true;
    }

    function apple() {
        return (
            /iPad|iPhone|iPod/.test(navigator.userAgent) ||
            (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)
        );
    }

    function installText() {
        if (standalone()) return 'Running as an installed app.';
        if (installEvent) return 'Add Delvionics to this device as a standalone app.';
        if (worker === 'failed' || worker === 'unsupported')
            return 'Installing needs HTTPS with a certificate this device trusts. A self-signed certificate accepted after a warning still works in a browser tab. See the browser guide on the PC.';
        if (apple()) return 'In Safari, tap Share, then Add to Home Screen.';
        return 'Use the browser menu and choose Install app or Add to Home screen.';
    }

    // Register the shell worker. A certificate the device does not trust makes registration fail. Report that instead of retrying.
    if ('serviceWorker' in navigator && window.isSecureContext) {
        navigator.serviceWorker.register('/sw.js', { scope: '/' }).then(
            () => {
                worker = 'ready';
                notify();
            },
            async () => {
                // Offline update checks can reject even though an earlier registration still controls the page.
                const existing = await navigator.serviceWorker.getRegistration('/').catch(() => null);
                worker = existing ? 'ready' : 'failed';
                notify();
            },
        );
    } else {
        worker = 'unsupported';
    }

    window.addEventListener('beforeinstallprompt', (event) => {
        event.preventDefault();
        installEvent = event;
        notify();
    });
    window.addEventListener('appinstalled', () => {
        installEvent = null;
        notify();
        window.toast?.('Delvionics installed');
    });
    window.addEventListener('online', notify);
    window.addEventListener('offline', notify);

    async function install() {
        const prompt = installEvent;
        if (!prompt) return;
        installEvent = null;
        try {
            await prompt.prompt();
            await prompt.userChoice;
        } catch {
            // The browser can refuse a second prompt. Fall back to the menu guidance.
        }
        notify();
    }

    // Settings markup uses only static strings. Status text is assigned with textContent.
    function settings(container: HTMLElement) {
        container.innerHTML = `<h3>This device</h3>
      <label class="remember"><input type="checkbox" id="keepAwake">Keep screen awake</label>
      <p class="hint" id="wakeStatus" role="status"></p>
      <h3>Install app</h3>
      <p class="hint" id="installStatus"></p>
      <button type="button" id="install" hidden>Install Delvionics</button>
      <p class="hint" id="networkStatus"></p>`;
        const box = container.querySelector<HTMLInputElement>('#keepAwake')!;
        box.checked = wanted;
        box.onchange = async () => {
            box.disabled = true;
            const stored = await setKeepAwake(box.checked);
            box.disabled = false;
            if (!stored) window.toast?.('Browser storage is blocked. The setting lasts until this page closes.');
        };
        container.querySelector<HTMLButtonElement>('#install')!.onclick = install;
        paint();
    }

    function paint() {
        const status = document.getElementById('wakeStatus');
        if (status) status.textContent = wanted ? wakeText[wake] : wakeText.off;
        const box = document.querySelector<HTMLInputElement>('#keepAwake');
        if (box && !box.disabled) box.checked = wanted;
        const text = document.getElementById('installStatus');
        if (text) text.textContent = installText();
        const button = document.getElementById('install');
        if (button) button.hidden = !installEvent || standalone();
        const network = document.getElementById('networkStatus');
        if (network)
            network.textContent = navigator.onLine ? '' : 'No network. Actions are disabled until the PC is reachable.';
    }
    listeners.add(paint);

    const api = {
        settings,
        setKeepAwake,
        get keepAwake() {
            return wanted;
        },
        get wakeState() {
            return wanted ? wake : 'off';
        },
        get workerState() {
            return worker;
        },
        online: () => navigator.onLine !== false,
        subscribe(listener: () => void) {
            listeners.add(listener);
            return () => listeners.delete(listener);
        },
    };

    // Restore a saved preference. Some browsers need a visible page, which acquire() checks.
    if (wanted) acquire();
    return api;
}
window.delvionicsApp = createApp();