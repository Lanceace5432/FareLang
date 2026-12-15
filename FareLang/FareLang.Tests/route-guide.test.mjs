import assert from 'node:assert/strict';
import test from 'node:test';
import { guideEntry } from '../FareLang/wwwroot/js/route-guide.js';

const pending = { confidence: 'Not verified', distanceKm: null, fareEligible: false };
const mapEstimate = { distanceKm: 11.997, regularFare: 36.25, discountedFare: 29 };

test('a mapped planning price never becomes a certified distance or fare', () => {
    const row = guideEntry({ ...pending, mapEstimate }, 'database');
    assert.equal(row.confidence, 'Estimated');
    assert.equal(row.distance, 11.997);
    assert.equal(row.matrix, false);
    assert.equal(row.discounted, 29);
    assert.match(row.note, /not verified.*vehicle class pending/);
    assert.equal(guideEntry(pending, 'database').confidence, 'Not verified');
    assert.equal(guideEntry(pending, 'database').regular, null);
});

test('independent review wins and eligibility gates both prices', () => {
    const trip = { ...pending, confidence: 'Verified', mapEstimate, distanceKm: 7,
        regularFare: 24.25, discountedFare: 19.25 };
    const waiting = guideEntry(trip, 'database');
    assert.equal(waiting.distance, 7);
    assert.equal(waiting.confidence, 'Verified');
    assert.equal(waiting.regular, null);
    assert.equal(waiting.discounted, null);
    const approved = { ...trip, fareEligible: true, isMatrixFare: true };
    assert.equal(guideEntry(approved, 'database').matrix, true);
    assert.equal(guideEntry(approved, 'demo').matrix, false);
    const estimate = guideEntry({ ...approved, confidence: 'Estimated', isMatrixFare: false }, 'database');
    assert.equal(estimate.matrix, false);
    assert.equal(estimate.regular, 24.25);
});
