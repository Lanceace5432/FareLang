# REV-04.06 · Transfer integrity and rollback (#113)

## Integrated verification · 19 December 2026

[Tested commit fc01055](https://github.com/Lanceace5432/FareLang/commit/fc010551644557599160736e7f9b7053707e8cfe) incorporates [revision 026922a](https://github.com/Lanceace5432/FareLang/commit/026922a80887a78120b06f74068e82e50c0548c6), including the shared writer and its no-replay safeguards. The original [c521757 run](https://github.com/Lanceace5432/FareLang/commit/c521757c150599f5bc38e989443d652e275d35a7) used the earlier writer.

| NUnit fixture | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| TransferValidationNUnitTests | 47 | 0 | 0 |
| TransferTransactionSimulationTests | 5 | 0 | 0 |
| TransferSqlServerTests | 5 | 0 | 0 |
| TransferApprovedSnapshotTests | 16 | 0 | 0 |
| **Total across two filtered runs** | **73** | **0** | **0** |

Windows, .NET SDK 10.0.401, Release net10.0. The first run exercised 68 offline cases. The five explicit SQL tests used the same build on a newly created private SQL Server 2025 LocalDB 17.0.4025.3 instance with Windows authentication, MAXDOP 1, two-second query wait and 256 MB minimum server memory. The fixture removed its own test catalogs. Zero user databases remained before the instance was removed.

All inputs were synthetic. The 16 supplemental cases in [the validation file](../FareLang/FareLang.Tests/TransferValidationNUnitTests.cs) checked an unapproved 65-route file, seven short tables, four metadata changes, unexpected reviews, return endpoint precision, changed pair coverage and reversed input order. The five simulations exercised callbacks, including the revised instruction to stop after an uncertain outcome. They cannot establish SQL rollback.

## Acceptance review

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

## Separation from the authorized transfer

[Issue #99](https://github.com/Lanceace5432/FareLang/issues/99) is closed. The [acknowledged 2,953-row transfer](REV-02.04.md) is independent of these tests. This run used only the fixture writer and synthetic tables. It did not open the frozen database, access operational credentials or replay the approved transfer.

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

## Reproduce from the repository root

Run only on a test machine with the private instance name available. The SQL fixture creates its own temporary databases and removes only those it successfully created. The following server settings apply only to the newly created test instance.

```powershell
$project = 'FareLang/FareLang.Tests/FareLang.Tests.csproj'
dotnet test $project -c Release -p:NuGetAudit=false --filter 'FullyQualifiedName~TransferValidationNUnitTests|FullyQualifiedName~TransferTransactionSimulationTests|FullyQualifiedName~TransferApprovedSnapshotTests'
if ($LASTEXITCODE) { throw 'Offline run failed' }
$instances = @(sqllocaldb info)
if ($LASTEXITCODE -or $instances -contains 'FareLang113_Test') { throw 'Require a new private instance' }
sqllocaldb create FareLang113_Test -s
if ($LASTEXITCODE) { throw 'Could not create test instance' }
sqlcmd -X -S '(localdb)\FareLang113_Test' -d master -E -C -b -Q "IF EXISTS (SELECT 1 FROM sys.databases WHERE database_id>4) THROW 51000, 'Unexpected user database', 1; EXEC sp_configure 'show advanced options', 1; RECONFIGURE; EXEC sp_configure 'query wait', 2; RECONFIGURE; EXEC sp_configure 'min server memory (MB)', 256; RECONFIGURE; EXEC sp_configure 'max degree of parallelism', 1; RECONFIGURE;"
if ($LASTEXITCODE) { throw 'Test instance setup failed' }
dotnet test $project -c Release --no-build --filter 'FullyQualifiedName~TransferSqlServerTests'
```

The earlier [integration rehearsal](https://github.com/Lanceace5432/FareLang/issues/113#issuecomment-7843432095) encountered a bulk-copy timeout before the duplicate-key assertion. The 19 December run passed all five SQL cases on the first attempt.
