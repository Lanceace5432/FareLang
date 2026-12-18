# Rhea’s rider walkthrough

[REV-05 · #124](https://github.com/Lanceace5432/FareLang/issues/124) · [Tested revision `ad43eea`](https://github.com/Lanceace5432/FareLang/commit/ad43eeac2fed69e22eec24e618fc732ecaff0a35) · [Browser check](../../../scripts/check-rhea-124.cjs)

**The Cubao → Quiapo demo trip matched across all four views.** The calculator, manual quote, Modern fare matrix and fares by stop showed **₱31.50 regular** and **₱25.00 discounted** for 10 km. The calculator and quote showed a ₱6.50 discount.

Rhea Mae V. Cagil · 18 December 2026 · Chrome 159 · `frontend` profile · Demo matrix v1

## Walkthrough and screenshots

Both runs passed. The links open the original screenshots at their captured viewport sizes. The phone run used Chrome touch emulation.

| Step | What happened | Desktop 1440 × 900 | Phone 390 × 844 |
|---|---|---|---|
| 1. Correct an unknown stop | Tabbing out of Origin showed **Choose a stop from the list**. Entering Cubao cleared the error and the invalid state. | [Field error](invalid-stop-1440.png) | [Field error](invalid-stop-390.png) |
| 2. Select Quiapo | Right Arrow selected Modern and Discounted. The result showed 10 km, ₱25.00 and **Demo only**. | [Trip](trip-1440.png) | [Trip](trip-390.png) |
| 3. Estimate by distance | For Modern and Student, the browser blocked 51 km. Correcting it to 10 km produced the same fare breakdown. | [Quote](quote-1440.png) | [Quote](quote-390.png) |
| 4. Compare the guides | **View fare matrix** opened Modern. Row 10 matched the quote. **Fares by stop** also showed the same prices for Quiapo from Cubao. | [By stop](by-stop-1440.png) | [By stop](by-stop-390.png) |
| 5. Switch to Traditional | The keyboard picker changed the guide. End reached row 50, showing ₱106.00 regular and ₱84.75 discounted. **Calculate fare** returned to the calculator. | [Last row](traditional-1440.png) | [Last row](traditional-390.png) |

The skip link reached the main content on the calculator and quote pages. Escape returned focus to **Fares by stop** after closing its dialog and to **Trip details** after closing the phone panel. Both matrices had 50 rows. The phone layout stacked the quote below the form and kept the table headers visible while scrolling.

No captured page overflowed horizontally. The walkthrough found no broken link on the tested path, local HTTP error or uncaught page exception. It used synthetic stops without geolocation, login or a SQL Server connection.

## Repeat the check

Use the [project prerequisites](../../../README.md#build-from-a-clean-checkout), Node.js and local Chrome. From the repository root, run the demo on a separate port.

```powershell
dotnet run --project FareLang/FareLang --launch-profile frontend --urls http://localhost:5124
```

In another terminal at the repository root, install the test dependency if needed and run the check. The script confirms that `/api/routes` reports `demo` before taking screenshots. It replaces the ten PNGs in this directory.

```powershell
npm install --no-save --package-lock=false playwright-core@1.62.1
node scripts/check-rhea-124.cjs http://localhost:5124
```

The test uses fresh browser contexts with service workers blocked. Fonts and map tiles depend on network access. The prices come from the local demo.

## Contributions to revision

| Issue | Work | Pull request | Commit |
|---|---|---|---|
| [#96](https://github.com/Lanceace5432/FareLang/issues/96) | SQL Server setup and context | [#139](https://github.com/Lanceace5432/FareLang/pull/139) | [`a57f809`](https://github.com/Lanceace5432/FareLang/commit/a57f809f99c4b298831c605ed5ffd9c16cf3da47) |
| [#97](https://github.com/Lanceace5432/FareLang/issues/97) | Mappings and repeatable migrations | [#145](https://github.com/Lanceace5432/FareLang/pull/145) | [`b233c96`](https://github.com/Lanceace5432/FareLang/commit/b233c9682f457743819a6cffe6f0f18b7837628c) |
| [#100](https://github.com/Lanceace5432/FareLang/issues/100) | Draft creation and effective fares | [#152](https://github.com/Lanceace5432/FareLang/pull/152) | [`4fd5ef3`](https://github.com/Lanceace5432/FareLang/commit/4fd5ef3f5909caa7861d5ae6f1d47ce793cb329a) |
| [#118](https://github.com/Lanceace5432/FareLang/issues/118) | ERD and SQL Server dictionary | [#153](https://github.com/Lanceace5432/FareLang/pull/153) | [`414341f`](https://github.com/Lanceace5432/FareLang/commit/414341f91cb1b8fdaff4427182d8816c2bbd057b) |
| [#112](https://github.com/Lanceace5432/FareLang/issues/112) | NUnit fare workflow cases | [#154](https://github.com/Lanceace5432/FareLang/pull/154) | [`904cfa4`](https://github.com/Lanceace5432/FareLang/commit/904cfa424371f870ff0ec2d93bc587eeb020d90f) |
| [#109](https://github.com/Lanceace5432/FareLang/issues/109) | EF mapping and migration tests | [#155](https://github.com/Lanceace5432/FareLang/pull/155) | [`b3b4f3d`](https://github.com/Lanceace5432/FareLang/commit/b3b4f3dd7d24aa42c2bc4e6d949ae4aaf518474e) |

## Team follow-up

This is one member’s walkthrough on `rev-05-rhea-ui-verification`. Keep #124 open for the other members and integrated testing.

- [#105 rider accessibility results](../../rev105/README.md) cover the earlier keyboard checks. Add the results of [#114 desktop and mobile regression](https://github.com/Lanceace5432/FareLang/issues/114), [#122 navigation audit](https://github.com/Lanceace5432/FareLang/issues/122) and [#123 SQL Server workflows](https://github.com/Lanceace5432/FareLang/issues/123) when available. Authenticated sign-in and fare management still need integrated coverage.
- The repository was private on 18 December. The signed-out page returned HTTP 404. Repeat the access check after the owner’s visibility decision.
- A limited pattern check of the history reachable from `ad43eea` found an older SQLite snapshot and its sidecar files. Its tables contained one fare version, two fare rules and database metadata. Review the history, including binary files and screenshots, before any public release. The check did not certify the entire repository for publication.
