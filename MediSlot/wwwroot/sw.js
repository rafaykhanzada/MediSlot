/* ==========================================================================
   MediSlot · sw.js — service worker (makes AIMS an installable PWA)

   What is cached, and what is never cached:
   - Static files (/assets/*, icons, manifests): cached on first use and refreshed in the
     background, so screens open fast and still look right on a slow connection.
   - The offline page: cached at install, shown when a page can't be reached.
   - Pages and data (appointments, patients, bills): NEVER cached. They are private medical
     records and must always be current; a shared phone or reception PC must not keep them.
   - POST requests (forms, actions) always go straight to the server.

   Bump VERSION when this file or offline.html changes; old caches are removed on activate.
   ========================================================================== */
'use strict';

const VERSION = 'v1';
const SHELL_CACHE = 'aims-shell-' + VERSION;
const ASSET_CACHE = 'aims-assets-' + VERSION;
const OFFLINE_URL = '/offline.html';
const MAX_ASSETS = 80;

const PRECACHE = [OFFLINE_URL, '/favicon.svg', '/favicon.ico', '/icon-192.png'];

self.addEventListener('install', (event) => {
    event.waitUntil(
        caches.open(SHELL_CACHE)
            .then((cache) => cache.addAll(PRECACHE.map((url) => new Request(url, { cache: 'reload' }))))
            .then(() => self.skipWaiting())
    );
});

self.addEventListener('activate', (event) => {
    event.waitUntil(
        caches.keys()
            .then((keys) => Promise.all(keys
                .filter((key) => key.startsWith('aims-') && key !== SHELL_CACHE && key !== ASSET_CACHE)
                .map((key) => caches.delete(key))))
            .then(() => self.clients.claim())
    );
});

function isStaticAsset(url) {
    return url.pathname.startsWith('/assets/')
        || /^\/(favicon\.(ico|svg)|apple-touch-icon\.png|icon-[\w-]+\.png|[\w-]+\.webmanifest)$/.test(url.pathname);
}

async function trim(cache) {
    const keys = await cache.keys();
    for (let i = 0; i < keys.length - MAX_ASSETS; i++) { await cache.delete(keys[i]); }
}

// Stale-while-revalidate: answer from the cache at once, refresh it from the network.
async function staticAsset(request) {
    const cache = await caches.open(ASSET_CACHE);
    const cached = await cache.match(request);
    const fresh = fetch(request).then((response) => {
        if (response.ok && response.type === 'basic') {
            cache.put(request, response.clone()).then(() => trim(cache));
        }
        return response;
    }).catch(() => cached);
    return cached || fresh;
}

// Pages: always from the network; the offline page only when the network fails.
async function page(request) {
    try {
        return await fetch(request);
    } catch (err) {
        const offline = await caches.match(OFFLINE_URL);
        return offline || Response.error();
    }
}

self.addEventListener('fetch', (event) => {
    const request = event.request;
    if (request.method !== 'GET') { return; }
    const url = new URL(request.url);
    if (url.origin !== self.location.origin) { return; }

    if (request.mode === 'navigate') {
        event.respondWith(page(request));
    } else if (isStaticAsset(url)) {
        event.respondWith(staticAsset(request));
    }
    // Everything else (JSON, partial views, downloads) goes to the network untouched.
});
