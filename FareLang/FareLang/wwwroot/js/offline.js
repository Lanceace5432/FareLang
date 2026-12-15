if ('serviceWorker' in navigator && window.isSecureContext) {
    navigator.serviceWorker.register('/sw.js').catch(() => {
        // Private browsing or storage restrictions can disable offline reloads.
        console.warn('Offline reload is unavailable in this browser.');
    });
}
