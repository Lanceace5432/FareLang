// Cache only a dedicated anonymous view and its local dependencies. Never cache
// a live MVC page, an account, map tiles, or a response to a form submission.
const cacheName = 'farelang-calculator-v14';
const shell = '/Calculator/Offline';
const assets = [
    '/lib/bootstrap/dist/css/bootstrap.min.css',
    '/js/offline.js', '/js/calculator-data.js', '/js/calculator-map.js',
    '/js/coverage.js', '/js/coverage-path.js', '/js/coverage-index.js', '/css/coverage.css',
    ...Array.from({ length: 6 }, (_, i) => '/coverage/osm-20261206-' + (i + 1) + '.json'),
    '/css/public.css', '/css/mobile-tabs.css', '/css/calculator.css',
    '/images/admin-login/logo-mark.png'
];

self.addEventListener('install', event => {
    event.waitUntil((async () => {
        const cache = await caches.open(cacheName);
        await cache.addAll([shell, ...assets].map(path =>
            new Request(path, { credentials: 'omit', redirect: 'error', cache: 'reload' })));
        // Vercel may serve new scripts while Render is still building the Razor
        // view. Leave the previous worker active until the shell also supports fares.
        const offline = await cache.match(shell);
        if (!offline || !(await offline.text()).includes('id="coverageUse"')) {
            throw new Error('Waiting for the matching calculator view');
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

self.addEventListener('fetch', event => {
    const request = event.request;
    const url = new URL(request.url);
    if (request.method !== 'GET' || url.origin !== self.location.origin) return;

    const navigation = request.mode === 'navigate' &&
        /^\/(?:calculator(?:\/(?:index|offline))?\/?)?$/i.test(url.pathname);
    if (!navigation && !assets.includes(url.pathname)) return;

    event.respondWith((async () => {
        // Dated public extracts are immutable. A trip selection does not need a network request.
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
