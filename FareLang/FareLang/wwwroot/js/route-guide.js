import { fetchRoutes, labelStops, canShowFare } from './calculator-data.js';

// Only show route-based amounts. A straight-line fallback belongs to the
// calculator and would be misleading in a stop-to-stop fare guide.
export function guideEntry(journey, source) {
    const reviewed = journey.distanceKm != null;
    const mapped = !reviewed && source === 'database' ? journey.mapEstimate : null;
    const fare = canShowFare(journey, source) ? journey : mapped;
    return {
        distance: reviewed ? journey.distanceKm : mapped?.distanceKm ?? null,
        confidence: mapped ? 'Estimated' : journey.confidence,
        note: source === 'demo' ? 'Demo only' : mapped
            ? (journey.fareEligible ? 'Mapped path · distance not verified' : 'Distance not verified · vehicle class pending')
            : !journey.fareEligible ? 'Vehicle class pending'
            : !fare ? 'No route fare' : journey.isMatrixFare ? 'Matrix fare' : 'Estimated fare',
        matrix: source === 'database' && fare === journey && journey.isMatrixFare === true,
        regular: fare?.regularFare ?? null,
        discounted: fare?.discountedFare ?? null
    };
}

function setup(dialog) {
    const button = document.getElementById('routeGuideButton');
    const status = dialog.querySelector('.guide-status');
    const choices = dialog.querySelector('#routeChoices');
    const origin = dialog.querySelector('select');
    const list = dialog.querySelector('ul');
    const { source, version, date } = dialog.dataset;
    const pesos = value => '₱' + value.toFixed(2);
    const element = (tag, text) => {
        const node = document.createElement(tag);
        node.textContent = text;
        return node;
    };
    let loading = false;

    function show(data) {
        const stops = labelStops(data);
        const labels = new Map(stops.map(s => [s.id, s.label]));
        const journeys = data.journeys.filter(j => j.vehicle === 'Modern');
        const origins = new Set(journeys.map(j => j.originId));
        if (!origins.size) {
            status.textContent = 'No Modern journeys are available.';
            return;
        }
        const previous = origin.value;
        origin.replaceChildren(...stops.filter(s => origins.has(s.id))
            .sort((a, b) => a.label.localeCompare(b.label))
            .map(s => new Option(s.label, s.id)));
        if (origins.has(previous)) origin.value = previous;

        function render() {
            const rows = journeys.filter(j => j.originId === origin.value);
            list.replaceChildren(...rows.map(j => {
                const entry = guideEntry(j, source);
                const row = document.createElement('li');
                const badge = element('span', entry.confidence);
                badge.dataset.confidence = entry.confidence;
                const amount = entry.regular == null ? 'Fare unavailable'
                    : (entry.matrix ? '' : 'Est. ') + pesos(entry.regular) + ' regular · ' +
                        pesos(entry.discounted) + ' discounted';
                row.append(element('strong', labels.get(j.destinationId)), badge,
                    element('small', (entry.distance == null ? '' : entry.distance + ' km · ') + entry.note),
                    element('div', amount));
                return row;
            }));
            status.textContent = (source === 'demo' ? 'Demo · ' : '') + 'Matrix v' + data.version +
                ' · ' + rows.length + (rows.length === 1 ? ' destination' : ' destinations');
        }
        origin.onchange = render;
        render();
        choices.hidden = false;
    }

    dialog.querySelector('#closeRouteGuide').onclick = () => dialog.close();
    button.hidden = false;
    button.onclick = async () => {
        dialog.showModal();
        if (loading) return;
        loading = true;
        choices.hidden = true;
        status.textContent = 'Checking published routes…';
        try {
            const { data } = await fetchRoutes(source);
            if (String(data.version) !== version || data.effectiveDate !== date) {
                status.textContent = 'The fare matrix changed. Reload this page to see current fares.';
                return;
            }
            show(data);
        } catch {
            status.textContent = 'Route data unavailable. Reconnect and reopen this guide.';
        } finally {
            loading = false;
        }
    };
}

if (typeof document !== 'undefined') setup(document.getElementById('routeGuide'));
