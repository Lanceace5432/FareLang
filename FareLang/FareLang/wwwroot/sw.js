// Cache only a dedicated anonymous view and its local dependencies. Never cache
// a live MVC page, an account, map tiles, or a response to a form submission.
const cacheName = 'farelang-calculator-v36';
const shell = '/Calculator/Offline';
const assets = [
    '/lib/leaflet/leaflet.css', '/lib/leaflet/leaflet.js',
    '/lib/leaflet/images/layers.png', '/lib/leaflet/images/layers-2x.png',
    '/fonts/inter.woff2', '/fonts/jockey-one.woff2',
    '/lib/bootstrap/dist/css/bootstrap.min.css', '/lib/bootstrap/dist/js/bootstrap.bundle.min.js',
    '/js/offline.js', '/js/calculator-data.js', '/js/calculator-map.js',
    '/js/coverage.js', '/js/coverage-path.js', '/js/coverage-index.js', '/js/stop-dropdown.js',
    ...Array.from({ length: 6 }, (_, i) => '/coverage/osm-20261206-' + (i + 1) + '.json'),
    '/css/public.css', '/css/mobile-tabs.css', '/css/calculator.css',
    '/images/admin-login/logo-mark.png'
];

self.addEventListener('install', event => {
    event.waitUntil((async () => {
        // Validate the anonymous shell before writing it to Cache Storage. A login
        // response or an older view must never replace the last usable installation.
        const entries = await Promise.all([shell, ...assets].map(async path => {
            const response = await fetch(path, { credentials: 'omit', redirect: 'error', cache: 'no-store' });
            if (!response.ok) throw new Error('Calculator asset unavailable');
            if (path === shell) {
                const html = await response.clone().text();
                if (!html.includes('id="destinationOptions"') || html.includes('id="coverageTrip"') ||
                    !html.includes('id="routeNotice"') || html.includes('__RequestVerificationToken'))
                    throw new Error('Invalid offline calculator');
            } else if (response.headers.get('content-type')?.includes('text/html')) {
                throw new Error('Unexpected page instead of calculator asset');
            }
            return [path, response];
        }));
        const cache = await caches.open(cacheName);
        await Promise.all(entries.map(([path, response]) => cache.put(path, response)));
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

self.addEventListener('fetch', event => {
    const request = event.request;
    const url = new URL(request.url);
    if (request.method !== 'GET' || url.origin !== self.location.origin) return;

    // Let the browser load the landing page even during a slow server start.
    const navigation = request.mode === 'navigate' &&
        /^\/calculator(?:\/(?:index|offline))?\/?$/i.test(url.pathname);
    if (!navigation && !assets.includes(url.pathname)) return;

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
