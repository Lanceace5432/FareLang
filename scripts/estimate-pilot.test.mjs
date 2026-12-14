import assert from 'node:assert/strict';
import { test } from 'node:test';
import { estimate, pathLegs } from './estimate-pilot.mjs';

const a = [121, 14.5], b = [121, 14.51], c = [121.01, 14.51];

test('follows the turn, trims both ends and measures lateral offsets separately', () => {
    const stops = [[121.0001, 14.502], b, [121.005, 14.51]];
    const result = estimate([a, b, c], stops);
    assert.deepEqual(result, [
        { cumulative_km: 0, offset_m: 10.8 },
        { cumulative_km: 0.89, offset_m: 0 },
        { cumulative_km: 1.428, offset_m: 0 }
    ]);
});

test('rejects invalid or degenerate geometry', () => {
    assert.throws(() => estimate([a], [a, b]), /Invalid NCR/);
    assert.throws(() => estimate([a, b], [[NaN, 14.5], b]), /Invalid NCR/);
    assert.throws(() => estimate([a, b], [a, [0, 0]]), /Invalid NCR/);
    assert.throws(() => estimate([a, a, b], [a, b]), /Duplicate/);
});

test('rejects distant platforms and competing passes at the same platform', () => {
    assert.throws(() => estimate([a, b], [a, c]), /too far/);
    assert.throws(() => estimate([a, b, a], [a, b]), /Ambiguous/);
    const parallel = [a, b, [121.00005, 14.51], [121.00005, 14.5]];
    assert.throws(() => estimate(parallel, [[121, 14.505], b]), /Ambiguous/);
});

test('rejects reversed visits and distances tied after metre rounding', () => {
    assert.throws(() => estimate([a, b], [b, a]), /Non-increasing/);
    assert.throws(() => estimate([a, b], [a, [121, 14.500001]]), /Non-increasing/);
});

test('splits the directed line on projected stops, preserving turns even on shared segments', () => {
    assert.deepEqual(pathLegs([a, b, c], [[121, 14.502], [121, 14.503], [121.005, 14.51]]), [
        [[14.502, 121], [14.503, 121]],
        [[14.503, 121], [14.51, 121], [14.51, 121.005]]
    ]);
    assert.deepEqual(pathLegs([a, b, c], [a, b, c]), [
        [[14.5, 121], [14.51, 121]], [[14.51, 121], [14.51, 121.01]]
    ]);
});

test('all 157 clipped paths agree with the reference platform differences within two metres', async () => {
    const { readFile } = await import('node:fs/promises');
    const { trips } = JSON.parse(await readFile(new URL('../FareLang/FareLang/Data/PilotMap.json', import.meta.url)));
    // Independently sum the shipped vertices using the spherical law of cosines.
    // This checks rendering consistency only, not the accuracy of the map.
    function length([y1, x1], [y2, x2]) {
        const rad = Math.PI / 180;
        return 6371008.8 * Math.acos(Math.min(1, Math.sin(y1 * rad) * Math.sin(y2 * rad) +
            Math.cos(y1 * rad) * Math.cos(y2 * rad) * Math.cos((x2 - x1) * rad)));
    }
    let pairs = 0;
    for (const { stops, legs } of trips) {
        assert.equal(legs.length, stops.length - 1);
        for (let i = 0; i < legs.length; i++) {
            let metres = 0;
            for (let j = i; j < legs.length; j++) {
                const leg = legs[j];
                if (j) assert.deepEqual(leg[0], legs[j - 1].at(-1));
                for (const [index, p] of leg.entries()) if (index) metres += length(leg[index - 1], p);
                const expected = (stops[j + 1].km - stops[i].km) * 1000;
                assert.ok(Math.abs(metres - expected) < 2, 'Check the path between visits ' + i + ' and ' + (j + 1));
                pairs++;
            }
        }
    }
    assert.equal(pairs, 157);
});
