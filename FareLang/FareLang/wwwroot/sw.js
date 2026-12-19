// Cache only the anonymous shell and its public local assets. External street
// tiles, authenticated pages, API responses and form posts stay out of this cache.
const cacheName = 'farelang-calculator-v43';
const calculatorScript = /^\/js\/(calculator-map|offline)\.[a-z0-9]+\.js$/;
const streets = '/maps/metro-manila-20261218.pmtiles';
const shell = '/Calculator/Offline';
const assets = [
    '/lib/leaflet/leaflet.css', '/lib/leaflet/leaflet.js',
    '/lib/leaflet/images/layers.png', '/lib/leaflet/images/layers-2x.png',
    '/lib/protomaps-leaflet/protomaps-leaflet.js',
    '/fonts/inter.woff2', '/fonts/jockey-one.woff2',
    '/lib/bootstrap/dist/css/bootstrap.min.css', '/lib/bootstrap/dist/js/bootstrap.bundle.min.js',
    '/js/calculator-data.js',
    '/js/coverage.js', '/js/coverage-path.js', '/js/coverage-index.js', '/js/stop-dropdown.js',
    ...Array.from({ length: 6 }, (_, i) => '/coverage/osm-20261206-' + (i + 1) + '.json'),
    '/css/public.css', '/css/mobile-tabs.css', '/css/calculator.css',
    '/images/admin-login/logo-mark.png'
];

self.addEventListener('install', event => {
    event.waitUntil((async () => {
        // Validate the anonymous shell before writing it to Cache Storage. A login
        // response or an older view must never replace the last usable installation.
        const settings = { credentials: 'omit', redirect: 'error', cache: 'no-store' };
        const page = await fetch(shell, settings);
        if (!page.ok) throw new Error('Calculator unavailable');
        const html = await page.clone().text();
        if (!html.includes('id="destinationOptions"') || html.includes('id="coverageTrip"') ||
            html.includes('id="openDistance"') || !html.includes('id="routeNotice"') ||
            html.includes('__RequestVerificationToken'))
            throw new Error('Invalid offline calculator');

        // Cache only the two build-specific script URLs referenced by this shell.
        const scripts = new Map();
        for (const [, path] of html.matchAll(/<script\b[^>]*\bsrc="([^"]+)"/g)) {
            const match = calculatorScript.exec(path);
            if (match) scripts.set(match[1], path);
        }
        if (scripts.size !== 2) throw new Error('Missing calculator scripts');
        const entries = await Promise.all([...assets, ...scripts.values()].map(async path => {
            const response = await fetch(path, settings);
            if (!response.ok || response.headers.get('content-type')?.includes('text/html'))
                throw new Error('Calculator asset unavailable');
            return [path, response];
        }));
        entries.push([shell, page]);
        const cache = await caches.open(cacheName);
        await Promise.all(entries.map(([path, response]) => cache.put(path, response)));
        // The localhost demo can keep the regional archive across offline reloads.
        // Hosted clients fetch only the byte ranges needed for their viewport.
        if (['localhost', '127.0.0.1', '[::1]'].includes(self.location.hostname)) {
            try {
                const response = await fetch(streets, { credentials: 'omit', redirect: 'error' });
                if (response.status === 200 && !response.headers.get('content-type')?.includes('text/html'))
                    await cache.put(streets, response);
            } catch {
                // Low storage must not prevent the calculator itself from installing.
            }
        }
        await self.skipWaiting();
    })());
});

self.addEventListener('activate', event => {
    event.waitUntil((async () => {
        for (const name of await caches.keys()) {
            if (name.startsWith('farelang-calculator-') && name !== cacheName)
                await caches.delete(name);
        }
        await self.clients.claim();
    })());
});

// PMTiles reads single, explicit byte ranges. Cache Storage holds a whole file,
// so return just the requested slice even when localhost is unreachable.
let archive;
async function streetRange(request, range) {
    archive ??= caches.open(cacheName).then(cache => cache.match(streets)).then(file => file?.blob());
    const file = await archive;
    if (!file) return fetch(request);
    const start = Number(range[1]);
    const end = Math.min(Number(range[2]), file.size - 1);
    if (start > end)
        return new Response(null, { status: 416, headers: { 'Content-Range': 'bytes */' + file.size } });
    return new Response(file.slice(start, end + 1), {
        status: 206,
        headers: { 'Content-Range': `bytes ${start}-${end}/${file.size}`, 'Content-Length': end - start + 1 }
    });
}

self.addEventListener('fetch', event => {
    const request = event.request;
    const url = new URL(request.url);
    if (request.method !== 'GET' || url.origin !== self.location.origin) return;
    if (url.pathname === streets) {
        const range = /^bytes=(\d+)-(\d+)$/.exec(request.headers.get('Range'));
        if (range) event.respondWith(streetRange(request, range));
        return;
    }

    // Let the browser load the landing page even during a slow server start.
    const navigation = request.mode === 'navigate' &&
        /^\/calculator(?:\/(?:index|offline))?\/?$/i.test(url.pathname);
    if (!navigation && !assets.includes(url.pathname) && !calculatorScript.test(url.pathname)) return;

    event.respondWith((async () => {
        if (url.pathname.startsWith('/coverage/')) {
            const cached = await (await caches.open(cacheName)).match(url.pathname);
            if (cached) return cached;
        }
        try {
            const response = await fetch(request, { signal: AbortSignal.timeout(4500) });
            if (response.status < 500) return response;
        } catch {
            // Connection failed or stalled. Leave the last complete installation intact.
        }
        const cache = await caches.open(cacheName);
        return await cache.match(navigation ? shell : url.pathname) || Response.error();
    })());
});
