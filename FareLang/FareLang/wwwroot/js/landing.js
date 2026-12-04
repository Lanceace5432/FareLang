(() => {
    const sections = document.querySelectorAll('.hero-skyline, .steps-section');
    if (!sections.length || !('IntersectionObserver' in window)) return;

    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    if (reducedMotion.matches) return;

    const observer = new IntersectionObserver(entries => {
        for (const { target, isIntersecting } of entries) {
            if (!isIntersecting) continue;
            target.classList.remove('is-reveal-pending');
            target.classList.add('is-visible');
            observer.unobserve(target);
        }
    }, { threshold: 0, rootMargin: '0px 0px -24px 0px' });

    for (const section of sections) {
        section.classList.add('is-reveal-pending');
        observer.observe(section);
    }

    reducedMotion.addEventListener('change', event => {
        if (!event.matches) return;
        for (const section of sections) {
            section.classList.remove('is-reveal-pending', 'is-visible');
        }
        observer.disconnect();
    });
})();
