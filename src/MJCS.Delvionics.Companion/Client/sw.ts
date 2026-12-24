'use strict';
// Delvionics service worker: app shell only.
// Telemetry (/state), actions (/action), pairing (/pair), enrollment (/remember, /forget), any request with
// credentials and every other path go straight to the network and are never stored. The shell holds no secrets.
const worker = self as unknown as ServiceWorkerGlobalScope;
const CACHE = 'delvionics-shell-v11';
const SHELL = [
    '/',
    '/deck.css',
    '/editor.css',
    '/editor.js',
    '/layouts.js',
    '/flight-tools.js',
    '/widgets.css',
    '/mfd.css',
    '/widgets.js',
    '/app.js',
    '/accessibility.js',
    '/accessibility.css',
    '/custom.js',
    '/render.js',
    '/connection.js',
    '/manifest.webmanifest',
    '/icons/icon-192.png',
    '/icons/icon-512.png',
    '/icons/maskable-512.png',
    '/icons/apple-touch-icon.png',
];
const allowed = new Set(SHELL);
const TIMEOUT = 4000;

// Only same-origin GETs for an exact shell path, without query or Authorization header, are eligible.
function cacheable(request: Request) {
    if (request.method !== 'GET') return false;
    if (request.headers.has('Authorization')) return false;
    const url = new URL(request.url);
    return url.origin === worker.location.origin && !url.search && allowed.has(url.pathname);
}

worker.addEventListener('install', (event) => {
    event.waitUntil(
        caches
            .open(CACHE)
            // Fetch without cookies. The shell is public and must not depend on a device credential.
            .then((cache) =>
                cache.addAll(SHELL.map((path) => new Request(path, { cache: 'no-store', credentials: 'omit' }))),
            )
            .then(() => worker.skipWaiting()),
    );
});

worker.addEventListener('activate', (event) => {
    event.waitUntil(
        caches
            .keys()
            .then((keys) =>
                Promise.all(
                    keys
                        .filter(
                            (key) =>
                                (key.startsWith('delvionics-') || key.startsWith('stardeck-shell-')) && key !== CACHE,
                        )
                        .map((key) => caches.delete(key)),
                ),
            )
            .then(() => worker.clients.claim()),
    );
});

worker.addEventListener('fetch', (event) => {
    // Returning without respondWith leaves the request to the browser: network only, nothing cached.
    if (!cacheable(event.request)) return;
    event.respondWith(networkFirst(event.request));
});

// Network first so a companion update is picked up immediately. The cache only answers when the PC is unreachable.
async function networkFirst(request: Request) {
    const key = new URL(request.url).pathname;
    // Storage may be unavailable or full. It must never block a usable network response.
    const cache = await caches.open(CACHE).catch(() => null);
    try {
        const response = await fetch(request, { cache: 'no-store', signal: AbortSignal.timeout(TIMEOUT) });
        if (cache && response.ok && response.type === 'basic' && !response.redirected)
            await cache.put(key, response.clone()).catch(() => {});
        return response;
    } catch {
        const cached = await cache?.match(key).catch(() => undefined);
        return cached || Response.error();
    }
}