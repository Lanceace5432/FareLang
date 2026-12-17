# Rider keyboard and responsive checks

Run the Frontend profile with test data, then run the browser check from the repository root in a second terminal. It uses local Chrome and writes only screenshots of demo pages.

```sh
dotnet run --project FareLang/FareLang --launch-profile frontend --urls http://localhost:5105
npm install --no-save --package-lock=false playwright-core
node scripts/check-rider-105.cjs
```

| Viewport | Trip details | Fare guide | Manual quote |
| --- | --- | --- | --- |
| Phone 390 × 844 | [Passed](trip-390.png) | [Passed](guide-390.png) | [Passed](quote-390.png) |
| Desktop 1440 × 900 | [Passed](trip-1440.png) | [Passed](guide-1440.png) | [Passed](quote-1440.png) |

- Tab to the skip link and press Enter. On mobile, Tab to Trip details and press Enter. An unknown origin shows a field error on blur. Replace it with Cubao and select Quiapo as the destination.
- Use arrow keys to switch to Modern and Discounted. The demo estimate is ₱25.00. On mobile, Escape closes the panel and returns focus to its toggle.
- Use the phone tabs to open the matrix and return to the calculator. In the focused table, End scrolls the rows. Enter opens the vehicle picker and Tab then Enter selects Modern. Both guides contain 50 rows.
- The quote form blocks 51 km. A valid 5 km submission opens the fare breakdown. The checks also assert that the captured pages have no horizontal document overflow.

Phone widths are emulated in Chrome. The run does not establish screen reader or physical device compatibility.
