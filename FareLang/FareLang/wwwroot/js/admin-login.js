(() => {
    const stage = document.querySelector('.login-stage');
    const content = document.querySelector('.login-content');
    const header = document.querySelector('.login-header');
    if (!stage || !content || !header) return;

    let pendingFrame = 0;
    function fitLogin() {
        cancelAnimationFrame(pendingFrame);
        pendingFrame = requestAnimationFrame(() => {
            // Use the visible height, including when the mobile keyboard opens.
            const height = window.visualViewport?.height ?? window.innerHeight;
            stage.style.setProperty('--login-viewport-height', `${height}px`);
            stage.style.setProperty('--login-art-scale', String(stage.clientWidth / 1440));
            const headerHeight = header.offsetTop + header.offsetHeight;
            stage.style.setProperty('--login-header-height', `${headerHeight}px`);

            // Layout dimensions are unscaled, so fitting never compounds on resize.
            // Reserve a little space for focus outlines and shadows at the edges.
            const scale = Math.min(
                1,
                Math.max(1, stage.clientHeight - headerHeight - 24) / content.scrollHeight,
                stage.clientWidth / content.scrollWidth
            );
            content.style.setProperty('--login-fit', String(scale));
            // Lift the mobile card gently, using only available space above it.
            const spareHeight = Math.max(0, stage.clientHeight - headerHeight - content.scrollHeight * scale);
            stage.style.setProperty('--login-mobile-lift', `${Math.min(20, Math.max(0, spareHeight / 2 - 12))}px`);
        });
    }

    const observer = new ResizeObserver(fitLogin);
    observer.observe(content);
    observer.observe(header);
    window.addEventListener('resize', fitLogin);
    window.visualViewport?.addEventListener('resize', fitLogin);
    document.fonts?.ready.then(fitLogin);
    fitLogin();
})();
