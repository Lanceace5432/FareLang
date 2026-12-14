// Vercel serves the public assets. Razor pages and the read-only route API
// stay on the ASP.NET host under the same browser origin.
function backendRewrites() {
    const origin = process.env.FARELANG_BACKEND_ORIGIN;
    if (!origin) {
        throw new Error('FARELANG_BACKEND_ORIGIN is required for the Vercel frontend.');
    }
    const backend = new URL(origin);
    if (backend.protocol !== 'https:' || backend.username || backend.password ||
        backend.pathname !== '/' || backend.search || backend.hash) {
        throw new Error('Set FARELANG_BACKEND_ORIGIN to the HTTPS origin of the ASP.NET service.');
    }
    return [{ source: '/:path*', destination: backend.origin + '/:path*' }];
}

export const config = {
    framework: null,
    outputDirectory: 'FareLang/FareLang/wwwroot',
    // Keep the whole rule dynamic so static validation cannot see a source without its destination.
    rewrites: backendRewrites()
};
