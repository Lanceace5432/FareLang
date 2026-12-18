# REV-04.06 · Transfer integrity and rollback (#113)

Local run on 18 December 2026 using revision `067b068` and #99 `fdae4e24`.
The source is synthetic. A DataTable reader exercises the numeric and date conversions.
No PostgreSQL connection, Supabase access or private records were used.

| NUnit coverage | Passed | Failed |
| --- | ---: | ---: |
| Source conversion, validation and pilot comparison | 47 | 0 |
| Simulated transaction callbacks | 5 | 0 |
| SQL Server LocalDB integration | 5 | 0 |

Only the LocalDB tests exercised SQL transactions. They ran the #99 target writer
against disposable databases built from the EF migration. To test SQL constraints,
the bad-row cases deliberately bypass source validation after constructing the fixture.
Duplicate trip keys, trailing spaces and missing route parents failed during the
Trips write. A separate connection found all nine tables empty after each failure.
The same check passed for interruptions after Routes and Trips and after both fare
identity tables. The latter test checks allocation separately because rolled-back
rows can leave used identities. A target with used identities must reject a retry.

Following the early interruption, the fixture committed to the separate fresh target
required by #99. A replay against that populated target was rejected. The counts
after commit and replay both matched the following expectations.

| Versions | Rules | Publications | Routes | Trips | Stops | Visits | Readings | Service reviews |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 3 | 6 | 1 | 65 | 65 | 151 | 215 | 27 | 2 |

Read-back preserved IDs 101, 205 and 309, the 1–3–4 visit sequence with a repeated
stop, 12 withheld distances and a 0.123456789 km reading. For the synthetic matrix
effective 1 January 2021, the traditional 4 km fare was ₱13.25. The modern 6 km
fare was ₱18.75 regular and ₱15.00 student.

Reviewed the #109 edge case in `7458cd0`. Publishing a second version must leave
the single draft slot available. The transfer fixture imports two published
versions plus one draft, permits the missing legacy audit, selects version 2 and
rejects a publication linked to the draft.

## Reproduce from the repository root

Run the explicit fixture separately. It uses Windows integrated authentication,
unique temporary files and only drops databases it successfully created. The
private LocalDB instance must have both #99 database names available.

```powershell
dotnet test FareLang/FareLang.Tests -c Release --filter 'FullyQualifiedName~TransferValidationNUnitTests|FullyQualifiedName~TransferTransactionSimulationTests'
sqllocaldb create FareLang113_Test -s
dotnet test FareLang/FareLang.Tests -c Release --no-build --filter 'FullyQualifiedName~TransferSqlServerTests'
```

The initial default-instance run timed out waiting for SQL memory grants.
The passing run used a dedicated SQL Server 2025 LocalDB instance with a
two-second query wait and 256 MB minimum server memory. The tests do not
change server settings. The callback simulations cover lost acknowledgements
and inspection failures only. They provide no database rollback evidence.
