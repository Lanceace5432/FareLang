# REV-04.06 · Transfer integrity and rollback (#113)

Local run on 18 December 2026 using revision `067b068` and #99 `fdae4e24`.
The source is synthetic. A DataTable reader exercises the numeric and date conversions.
No PostgreSQL connection, Supabase access or private records were used.

| NUnit coverage | Passed | Failed |
| --- | ---: | ---: |
| Source conversion, validation and pilot comparison | 47 | 0 |
| Simulated transaction callbacks | 5 | 0 |
| SQL Server LocalDB integration | 5 | 0 |

## Acceptance review

The tested change is [c521757](https://github.com/Lanceace5432/FareLang/commit/c521757c150599f5bc38e989443d652e275d35a7).
The three #113 criteria passed for the local fixture.

| Criterion | Evidence |
| --- | --- |
| Conversions and preservation | [Validation tests](../FareLang/FareLang.Tests/TransferValidationNUnitTests.cs) exercise exact numeric parsing, a leap day, UTC microseconds and a null distance. The SQL writer compares all mapped fields and the test reads back keys and ordered visits. |
| Bad rows, rollback and safe retry | [SQL tests](../FareLang/FareLang.Tests/TransferSqlServerTests.cs) cover three constraint failures and two interruption points. The early interruption test also commits to a fresh database and retries on that same populated database. |
| Counts, fares and sanitized results | The nine counts and three fare amounts below were checked after replay. The five [callback simulations](../FareLang/FareLang.Tests/TransferTransactionSimulationTests.cs) are counted separately. |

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

## Evidence reusable for #99

Under [revised #99](https://github.com/Lanceace5432/FareLang/issues/99), one verified transfer is sufficient. The five LocalDB tests cover invalid input, interruptions and replay on fixtures. They cannot certify the approved snapshot, private backup or retained SQL Server copy. The owner still needs to document the approved transfer, reconcile counts, fares, stop order and exclusions in SSMS and link route, fare and administrator persistence checks after restart from #103 and #121.

### Earlier fixture guide

The last column below records gaps in the original NUnit run only. Repeated rehearsals, identity recovery, a reusable importer and full environment restoration are outside revised #99. The [separate CLI results](https://github.com/Lanceace5432/FareLang/blob/57c9d88/docs/REV-02.04.md) add evidence. Rows rolled back in [E.4.2](https://github.com/Lanceace5432/FareLang/pull/162#issuecomment-7836413059) and [E.4.3](https://github.com/Lanceace5432/FareLang/pull/162#issuecomment-7836651934), but identity counters advanced and the strict unchanged-state checks failed.

The five SQL cases do not correspond one-to-one with the [five CLI scenarios](../tools/FareLang.Transfer/fixtures/README.md).
Three cases covered duplicate, malformed and orphan trips (SQL errors 2627, 547 and 547).
They supplement E.4.1 with real constraint failures after staging Routes.
The other two ran the post-identity failure and the combined interruption, commit and replay.

| #99 step | Reuse from the passing LocalDB run | Evidence still needed for the fixture guide |
| --- | --- | --- |
| E.4.1 | The writer staged 65 routes and 65 trips and raised the expected pre-identity exception. Its rollback check found unchanged identities. A new connection saw nine empty tables. | Restricted CLI execution and matching independent reports. |
| E.4.2 | All nine tables were empty after fare writes. The test checks the outcome against observed allocation and requires retry rejection if allocation changed. | The run did not record the individual before/after counters or which allocation branch ran. Capture both counters and the checkpoint log. |
| E.4.3 | The commit path exercised the shared field, view and headroom checks. | No successful full rehearsal rollback was exercised. Verify the no-argument mode on its own fresh baseline. |
| E.4.4 | The fixture commit returned successfully after checking 535 rows, 26 visits per view and identity headroom. | Independently verify the excluded control, schema, history and counters on the designated target. The in-memory fixture already excludes control 064. |
| E.4.5 | A second commit failed at the nonempty check. All nine committed counts were unchanged. | Compare complete committed reports on the same target and run ID. Counts alone cannot prove byte-for-byte equality. |

Reuse these assertions without repeating the NUnit run. The tests directly called
`TargetImport.ExecuteAsync` with in-memory tables. They produced no importer CLI
exit codes, restricted-account evidence or independent report hashes. Keep
[the earlier timeout comparison](../docs/REV-02.04.md) separate. It verified
unchanged state after SQL error -2 before the intended checkpoint.

## Reproduce from the repository root

Run the explicit fixture separately. It uses Windows integrated authentication,
unique temporary files and only drops databases it successfully created. The
private LocalDB instance must have both #99 database names available.

```powershell
dotnet test FareLang/FareLang.Tests -c Release --filter 'FullyQualifiedName~TransferValidationNUnitTests|FullyQualifiedName~TransferTransactionSimulationTests'
sqllocaldb create FareLang113_Test -s
# On the newly created, disposable instance only, reproduce the low-memory run settings.
sqlcmd -S '(localdb)\FareLang113_Test' -E -C -b -Q "EXEC sp_configure 'show advanced options', 1; RECONFIGURE; EXEC sp_configure 'query wait', 2; RECONFIGURE; EXEC sp_configure 'min server memory (MB)', 256; RECONFIGURE;"
dotnet test FareLang/FareLang.Tests -c Release --no-build --filter 'FullyQualifiedName~TransferSqlServerTests'
```

The initial default-instance run timed out waiting for SQL memory grants.
The passing run used a dedicated SQL Server 2025 LocalDB instance with a
two-second query wait and 256 MB minimum server memory. The tests do not
change server settings. The callback simulations cover lost acknowledgements
and inspection failures only. They provide no database rollback evidence.
