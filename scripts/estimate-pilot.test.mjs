import assert from 'node:assert/strict';
import { test } from 'node:test';
import { estimate } from './estimate-pilot.mjs';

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
