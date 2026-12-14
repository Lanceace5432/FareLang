# BE-08 · Fare matrix audit

**15 December 2026 · Metro Manila · Version 1, effective 28 September 2026**

The deployed [Traditional](https://farelang.vercel.app/FareMatrix/Traditional) and [Modern](https://farelang.vercel.app/FareMatrix/EJeep) pages each returned HTTP 200 with 50 rows. All **200 fare amounts matched** the two LTFRB guides. Both pages showed version 1 and the correct effective date. No rate change is needed for these guides.

## Evidence

The comparison used the **new** regular and student, senior and PWD columns for each kilometer in the two guides. The older fare columns on the same pages describe superseded rates. The PDFs are linked from [Baguio.ph's source list](https://baguio.ph/getting-around). Google Drive's SHA-256 metadata matched the local copies used to extract the figures.

| LTFRB guide | SHA-256 |
|---|---|
| [Traditional PUJ](https://drive.google.com/file/d/15IcGdAKFdlSAqaCy8SHh759e6OP8mIZF/view) | `7368f2f26c0759fc44fa5006408c89d50edb3cec7ca4bf9aec30efc2436e064d` |
| [Aircon Modern and Electric PUJ](https://drive.google.com/file/d/1xBNN-_KPeCwPeeYd4cAx1UtB2wMbA9NO/view) | `d1e219500a5858b69b3ae05cd3d3d84d2f63f85f38b6f3d8cfa4e18cb2759d3d` |

The [Presidential Communications Office](https://pco.gov.ph/news_releases/palace-govt-balances-transport-support-commuter-welfare-amid-fare-hike-and-rising-fuel-prices/) confirmed the new minimums on 28 September. [PTV](https://ptvnews.ph/ltfrb-releases-new-matrices-for-puv-fare-hikes-effective-sept-28/) reported the displayed minimums and per-kilometer increments for both columns. [PNA reported LTFRB enforcement of the ₱17 modern minimum on 18 November](https://www.pna.gov.ph/article/modern-jeepney-operator-summoned-over-noncompliance-with-p17-minimum-fare). The [agency's fare rates page](https://ltfrb.gov.ph/fare-rates/) returned HTTP 403 during this check. No superseding Metro Manila guide surfaced in the public sources reviewed through 15 December. Recheck the applicable guide before the next publication.

## Rates and rounding

| Fare class | Regular first 4 km | Regular per extra km | Discounted first 4 km before rounding | Discounted per extra km |
|---|---:|---:|---:|---:|
| Traditional | ₱14.00 | ₱2.00 | ₱11.20 | ₱1.60 |
| Air-conditioned Modern and Electric | ₱17.00 | ₱2.40 | ₱13.60 | ₱1.92 |

Round each final amount separately to the nearest ₱0.25. The discounted minimums display as ₱11.25 and ₱13.50. Applying 20% off an already rounded regular fare would change **11 of 50 Modern discounted rows** by ₱0.25.

| Example | Regular | Discounted | Why it matters |
|---|---:|---:|---|
| Traditional, 7 km | ₱20.00 | ₱16.00 | Three extra kilometers |
| Modern, 7 km | ₱24.25 | ₱19.25 | The unrounded amounts are ₱24.20 and ₱19.36. Applying the discount to ₱24.25 would produce ₱19.50 after rounding. |
| Modern, 10 km | ₱31.50 | ₱25.00 | The unrounded discounted fare is ₱25.12. |
| Modern, 13 km | ₱38.50 | ₱31.00 | Applying the discount to ₱38.50 would produce ₱30.75 after rounding. |

The guides list whole kilometers. Fractional distances in FareLang use proportional add-ons and remain estimates. These tables alone establish neither the distance traveled nor the service's eligibility. The Modern guide covers air-conditioned modern and electric PUJs. Confirm the applicable service class before showing a fare for the [Lawton–PITX pilot](BE-04.md).

## Repeat the checks

After restoring dependencies, run the fixture offline from the repository root.

```powershell
dotnet test FareLang/FareLang.Tests/FareLang.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~FareGuideAuditTests
```

[FareGuideAuditTests](../FareLang/FareLang.Tests/FareGuideAuditTests.cs) contains all 50 rows extracted from the two PDFs. It checks the demo repository and a fresh SQLite database initialized by [FareMatrixSeeder](../FareLang/FareLang/Data/FareMatrixSeeder.cs). The checks cover the public matrix model, regular and discounted fares on simulated eligible trips, and manual quotes for regular passengers, students, senior citizens and PWDs.

For a deployed check, open both public pages signed out. Confirm the publication number and effective date first. Match each row by distance and fare class against the guide for that publication. The December comparison used the returned HTML and checked all rows without writing to the hosted database. When a new guide takes effect, retain these original fixtures for historical quotes and add the new guide as a separate dated fixture.
