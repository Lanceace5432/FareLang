// The menu lives outside the scrolling Details panel so it can open above
// a field on a phone without resizing the sheet or clipping the last rows.
export function stopDropdown(input, choices, onChange, selected) {
    const menu = document.getElementById(input.getAttribute('aria-controls'));
    const panel = input.closest('.panel');
    const error = document.getElementById(input.id + 'Error');
    let options = [];
    let active = -1;
    const isOpen = () => menu.classList.contains('show');

    function close() {
        menu.classList.remove('show');
        input.setAttribute('aria-expanded', 'false');
        input.removeAttribute('aria-activedescendant');
        active = -1;
    }

    function position() {
        if (!isOpen()) return;
        const box = input.getBoundingClientRect();
        const bounds = panel.getBoundingClientRect();
        const top = window.visualViewport?.offsetTop ?? 0;
        const bottom = top + (window.visualViewport?.height ?? innerHeight);
        if (!box.width || box.bottom <= Math.max(top, bounds.top) || box.top >= Math.min(bottom, bounds.bottom)) {
            close();
            return;
        }
        const below = bottom - box.bottom - 12;
        const above = box.top - top - 12;
        const flip = below < 220 && above > below;
        menu.style.width = box.width + 'px';
        menu.style.left = box.left + 'px';
        menu.style.maxHeight = Math.max(0, Math.min(240, flip ? above : below)) + 'px';
        menu.style.top = (flip ? box.top - menu.offsetHeight - 4 : box.bottom + 4) + 'px';
    }

    function highlight(index) {
        menu.children[active]?.classList.remove('active');
        active = index;
        const item = menu.children[active];
        if (!item) return input.removeAttribute('aria-activedescendant');
        input.setAttribute('aria-activedescendant', item.id);
        item.classList.add('active');
        item.scrollIntoView({ block: 'nearest' });
    }

    function commit(stop) {
        close();
        input.value = stop.label;
        onChange(stop);
    }

    function open(query = '') {
        options = choices(query).filter(stop => (stop.optionLabel ?? stop.label).toLowerCase().includes(query));
        if (!options.length) return close();
        menu.replaceChildren(...options.map((stop, index) => {
            const item = document.createElement('div');
            item.id = menu.id + '-' + index;
            item.className = 'dropdown-item';
            item.setAttribute('role', 'option');
            item.dataset.stopId = stop.id;
            item.setAttribute('aria-selected', String(selected()?.id === stop.id));
            item.textContent = stop.optionLabel ?? stop.label;
            item.addEventListener('click', event => {
                commit(stop);
                if (event.pointerType === 'touch') input.blur();
            });
            return item;
        }));
        menu.scrollTop = 0;
        menu.classList.add('show');
        input.setAttribute('aria-expanded', 'true');
        position();
        if (isOpen()) highlight(options.findIndex(stop => stop.id === selected()?.id));
    }

    menu.addEventListener('mousedown', event => event.preventDefault());
    input.addEventListener('click', () => {
        if (isOpen()) return close();
        input.select();
        open();
    });
    input.addEventListener('input', () => {
        const query = input.value.trim().toLowerCase();
        const match = choices(query).find(stop => (stop.optionLabel ?? stop.label).toLowerCase() === query);
        // Edits must invalidate the previous price immediately, even before blur.
        onChange(match ?? null);
        if (match) close();
        else open(query);
    });
    input.addEventListener('blur', () => {
        close();
        if (input.value && !selected()) {
            input.setAttribute('aria-invalid', 'true');
            error.textContent = input.id === 'destinationInput' && document.getElementById('locationInput').value
                ? 'Choose a later stop in this direction.' : 'Choose a stop from the list.';
        }
    });
    input.addEventListener('keydown', event => {
        if (event.isComposing) return;
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault();
            if (!isOpen()) open();
            if (!isOpen()) return;
            const next = event.key === 'ArrowDown' ? active + 1 : active < 0 ? options.length - 1 : active - 1;
            highlight(Math.min(options.length - 1, Math.max(0, next)));
        } else if (isOpen() && event.key === 'Enter') {
            event.preventDefault();
            commit(options[Math.max(active, 0)]);
        } else if (isOpen() && event.key === 'Escape') {
            event.preventDefault();
            close();
        }
    });
    panel.addEventListener('scroll', position);
    window.addEventListener('resize', position);
    window.visualViewport?.addEventListener('resize', position);
    window.visualViewport?.addEventListener('scroll', position);
    function refresh() {
        if (document.activeElement === input && (isOpen() || (input.value && !selected()))) {
            open(selected() ? '' : input.value.trim().toLowerCase());
        }
    }
    return { close, refresh };
}
