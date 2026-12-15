const { chromium } = require('playwright');
const assert = require('node:assert/strict');
// Simulated responses in an isolated Chrome context only. No database writes.
const baseURL = new URL(process.argv[2] || 'http://localhost:5020');
assert.ok(baseURL.hostname === 'localhost' && !baseURL.username && !baseURL.password);
(async () => {
  const browser = await chromium.launch({channel:'chrome'});
  try {
    const ctx = await browser.newContext({baseURL:baseURL.origin,serviceWorkers:'block'});
    const page = await ctx.newPage();
    const stops = ['A','B','C','D'].map((id,i) => ({id,name:'Fixture '+id,lat:14.60+i*.01,lng:121}));
    const journeys = ['Verified','Estimated','Not verified'].map((confidence,i) => ({
      originId:'A',destinationId:stops[i+1].id,vehicle:'Modern',routeId:'TEST',confidence,
      fareEligible:i!==2, isMatrixFare:i===0, distanceKm:[7,8,null][i],
      regularFare:[24.25,26.5,null][i], discountedFare:[19.25,21.25,null][i]
    }));
    let version = 1;
    await page.route('**/api/routes*',route=>route.fulfill({json:{stops,journeys,source:'database',effectiveDate:'2026-09-28',version}}));
    await page.goto('/FareMatrix/EJeep');
    await page.click('#routeGuideButton');
    await page.waitForSelector('#guideRows li');
    assert.deepEqual(await page.locator('#guideRows span').allTextContents(),['Verified','Estimated','Not verified']);
    const labels=await page.locator('#guideRows li').allTextContents();
    assert.match(labels[0],/Matrix fare.*24.25/);
    assert.match(labels[1],/Estimated fare.*26.50/);
    assert.match(labels[2],/Fare unavailable/);
    await page.click('#closeRouteGuide');
    version=2;
    await page.click('#routeGuideButton');
    await page.getByText(/matrix changed/).waitFor();
    assert.equal(await page.isVisible('#guideRows'),false);
    version=1;
    await page.goto('/Calculator');
    await page.check('#vehicleModern');
    await page.fill('#locationInput','Fixture A');
    for(const [i,j] of journeys.entries()){
      await page.fill('#destinationInput','Fixture '+j.destinationId);
      assert.ok((await page.textContent('#distanceStatus')).startsWith(j.confidence));
      assert.equal(await page.textContent('#fareLabel'),['MATRIX FARE','ESTIMATED FARE','FARE'][i]);
      assert.equal(await page.textContent('#fareAmount'),['₱24.25','₱26.50','—'][i]);
    }
    console.log('3 confidence states, prices, suppression, and stale matrix version passed in private fixture context');
  }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
