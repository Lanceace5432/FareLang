(() => {
    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    if (!('IntersectionObserver' in window) || reducedMotion.matches) return;

    const reveals = document.querySelectorAll('.steps-section, .footer-layout > *');
    const observer = new IntersectionObserver(entries => {
        for (const { target, intersectionRatio } of entries) {
            target.classList.toggle('is-visible', intersectionRatio >= .05);
        }
    }, { threshold: .05, rootMargin: '0px 0px -64px 0px' });

    reveals.forEach(element => observer.observe(element));
    reducedMotion.addEventListener('change', event => {
        if (!event.matches) return;
        observer.disconnect();
        reveals.forEach(element => element.classList.remove('is-visible'));
    });
})();
