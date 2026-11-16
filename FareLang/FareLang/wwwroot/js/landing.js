(() => {
    const steps = document.querySelector('.steps-section');
    if (!steps || !('IntersectionObserver' in window)) return;

    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    if (reducedMotion.matches) return;

    const observer = new IntersectionObserver(entries => {
        if (!entries.some(entry => entry.isIntersecting)) return;
        steps.classList.remove('is-reveal-pending');
        steps.classList.add('is-visible');
        observer.disconnect();
    }, { threshold: 0, rootMargin: '0px 0px -24px 0px' });

    steps.classList.add('is-reveal-pending');
    observer.observe(steps);

    reducedMotion.addEventListener('change', event => {
        if (!event.matches) return;
        steps.classList.remove('is-reveal-pending', 'is-visible');
        observer.disconnect();
    });
})();
