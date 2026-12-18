# Issue #99 · Synthetic transfer lab for Rhea and Ace

**WIP.** Start with the offline checks and E.4.1. Do not run the whole guide as a batch. Each later scenario needs a separate decision. Use only disposable local databases on a test machine. Never supply operational settings, use `--commit`, resume Supabase, import private data or reset a target. [REV-02.04](../../../docs/REV-02.04.md) covers scope, the original evidence and recovery.

## 1. Prerequisites and clean build

- Windows x64, Git, .NET 10 SDK and ASP.NET Core runtime, 64-bit Windows PowerShell 5.1 with local account cmdlets and permission to run reviewed scripts. Keep local security policy intact. Use a new shell without operational environment variables, SQL aliases, startup scripts, tracing or transcription.
- PostgreSQL 17 with `psql` on PATH, UTF-8, local password authentication, loopback only on 127.0.0.1:5432. Use an isolated local cluster. SQL Server 2019+ named instance, compatibility level ≥130, Windows authentication, local shared memory and ODBC `sqlcmd.exe` on PATH. Use separate setup administrators for provisioning and restricted accounts for tests.
- Start in a new folder. Run the setup blocks from the WIP repository root. Stop on every unexpected exit. Use the same WIP SHA throughout. Schema setup uses the exact #145 commit already merged into revision, even when this WIP branch predates it.

```powershell
$ErrorActionPreference = 'Stop'
git clone -b rev-02-04-repeatable-transfer https://github.com/Lanceace5432/FareLang.git FareLang-99
if ($LASTEXITCODE) { throw 'Clone failed' }
Set-Location FareLang-99
git rev-parse HEAD
$fx = Join-Path $PWD 'tools\FareLang.Transfer\fixtures'
$schema = Join-Path (Split-Path $PWD.Path) 'FareLang-99-schema'
git worktree add --detach $schema b233c9682f457743819a6cffe6f0f18b7837628c
if ($LASTEXITCODE) { throw 'Missing schema commit or worktree collision' }
dotnet run --project tools/FareLang.Transfer.Offline
if ($LASTEXITCODE) { throw 'Offline checks failed' }
$publish = Join-Path $env:LOCALAPPDATA 'FareLang99-WIP-publish'
if (Test-Path $publish) { throw 'Choose an unused publish directory' }
dotnet publish tools/FareLang.Transfer/FareLang.Transfer.csproj -c Release --self-contained false -m:1 -o $publish
if ($LASTEXITCODE) { throw 'Publish failed' }
```

The [offline project](../../FareLang.Transfer.Offline) excludes the importer entry point. Expect 113 validation/pilot, 61 guard/transaction, 143 fixture and 37 copy simulations (354 total). Its checkpoint messages are simulated. No database service or credentials are needed for this check. It is separate from NUnit #113.

## 2. Synthetic PostgreSQL source · once per clean cluster

Check the local endpoint and both names before creating anything. Run in PowerShell:

```powershell
psql -X -W -h 127.0.0.1 -p 5432 -U postgres -d postgres
```

In psql, run this query first. Expect the local IPv4 address, port 5432, user postgres and two false values. Stop on any mismatch or existing name.

```sql
SELECT inet_server_addr(), inet_server_port(), current_user,
       EXISTS (SELECT FROM pg_database WHERE datname='farelang99_fixture') AS db_exists,
       EXISTS (SELECT FROM pg_roles WHERE rolname='farelang99_reader') AS role_exists;
```

Only on the empty isolated installation, enter these psql commands one at a time. Stop immediately on any error, including a failed reconnect. Use a unique private reader password.

```text
\set ON_ERROR_STOP on
CREATE ROLE farelang99_reader LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
\password farelang99_reader
CREATE DATABASE farelang99_fixture OWNER postgres ENCODING 'UTF8' TEMPLATE template0;
\connect farelang99_fixture postgres 127.0.0.1 5432
\conninfo
\i tools/FareLang.Transfer/fixtures/prepare-source.sql
\q
```

[Preparation](prepare-source.sql) reads only [PilotMap.json](../../../FareLang/FareLang/Data/PilotMap.json) for public stop/visit data and includes [route-stops.sql](../../../docs/route-stops.sql) and [pilot-distance-review.sql](../../../docs/pilot-distance-review.sql). Four transactions commit separately. Preserve partial failures. Do not rerun setup on an existing database.

Back in PowerShell, verify as the reader. Both checks run read-only and end in rollback.

```powershell
foreach ($file in 'verify-source.sql','verify-evidence.sql') {
    psql -X -W -h 127.0.0.1 -p 5432 -U farelang99_reader -d farelang99_fixture -f "$fx\$file"
    if ($LASTEXITCODE) { throw "Failed $file" }
}
```

Expect visible counts `3,6,1,66,66,153,218,28,3` and selected transit/evidence counts `65,65,151,215,27,2`. All ten global fare rows are included. Total 544 visible, 535 selected. [Manifest](routes.fixture.txt) contains two pilot directions and 001–063. Control 064 and eight dependent rows stay out. Require both fingerprints, RLS, default/active read-only, repeatable read, 26 visits per view, 14 eligible Estimated and 12 ineligible with null distances.

## 3. Restricted Windows identities and staging

Once on a clean test host, use elevated Windows PowerShell as the same developer, in the WIP root. Skip this block on an already provisioned lab. Never replace an existing account or stage. On partial failure stop and inspect created objects. Local accounts can inherit rights on other installed instances, so use an isolated host without unrelated data.

```powershell
$ErrorActionPreference = 'Stop'
$names = 'FL99_Rehearsal','FL99_Commit','FL99_Verifier'
if ((@(Get-LocalUser) + @(Get-LocalGroup)) | Where-Object { $_.Name -in $names }) { throw 'Name collision' }
if (Test-Path "$env:ProgramData\FareLang99-WIP") { throw 'Stage exists' }
foreach ($n in $names) {
    $pw = Read-Host "Unique Windows password for $n" -AsSecureString
    try {
        if (!$pw.Length) { throw 'Empty password' }
        New-LocalUser -Name $n -Password $pw -Description 'FareLang 99 isolated testing'
    } finally { $pw.Dispose() }
}
.\tools\FareLang.Transfer\fixtures\Stage-Fixture.ps1 -Publish "$env:LOCALAPPDATA\FareLang99-WIP-publish"
```

[Stage-Fixture.ps1](Stage-Fixture.ps1) copies published dependencies and the importer, route list, runner and verification SQL. It excludes application settings and verifies each copy. Writers can read the runtime and reports. Only the verifier among test users can write reports. Record the DLL hash. Do not share the developer profile or put credentials in the stage.

## 4. Create only the target for the approved scenario

Run **one line** from the scenario list as the SQL setup administrator from the WIP root. Restore the variables below in a new setup window. The example uses three local named instances to isolate the two identity-consuming rehearsals. Substitute real local instance names, without a host prefix. Alternatively use separate fresh disposable Windows labs with the same fixed database name. Never substitute CommitTest for Rehearsal.

```powershell
$fx = Join-Path $PWD 'tools\FareLang.Transfer\fixtures'
$schema = Join-Path (Split-Path $PWD.Path) 'FareLang-99-schema'
# E.4.1 only
& "$fx\New-FixtureTarget.ps1" -SchemaRoot $schema -Scenario Transit -Instance SQLEXPRESS
```

| Later stage | Setup command on a fresh target |
|---|---|
| E.4.2 | `& "$fx\New-FixtureTarget.ps1" -SchemaRoot $schema -Scenario Identity -Instance FL99ID` |
| E.4.3 | `& "$fx\New-FixtureTarget.ps1" -SchemaRoot $schema -Scenario Full -Instance FL99FULL` |
| E.4.4 | `& "$fx\New-FixtureTarget.ps1" -SchemaRoot $schema -Scenario Commit -Instance SQLEXPRESS` |
| E.4.5 | No setup. Reuse the proven E.4.4 commit, instance and run ID. |

[New-FixtureTarget.ps1](New-FixtureTarget.ps1) checks the local instance and name availability, creates only `FareLang99_Rehearsal` or `FareLang99_CommitTest`, sets process-local `ConnectionStrings__FareLangSqlServer`, checks `--check-database`, then applies `--schema-only` twice. It compares both official and [independent](verify-target.sql) reports under the setup account's local app data. Require one `20261217190243_InitialSqlServer` migration, empty objects and NULL identity last values. Do not use sample seeding. Setup is not idempotent. Never rerun after a partial failure.

[Exact grants](grant-fixture.sql) are applied only after both schema passes. No server-role membership or database ownership. Require CONNECT, database VIEW DEFINITION and SELECT on nine tables, two views and migration history. The verifier is denied schema writes. The writer gets INSERT on Routes and Trips for Transit, the two fare identity tables for Identity, or all nine for Full/Commit. Only the latter three scenarios grant table ALTER on the two identity tables for KeepIdentity. ALTER also permits structural changes, so limit these grants to disposable targets. No identity grants are needed for Transit. The lab setup for Commit creates its own scoped writer. It does not upgrade any existing read-only account.

## 5. Independent tests · one scenario at a time

Use separate Windows shells. Each password is entered at the Windows prompt. Open only the writer for the selected target.

```powershell
Set-Location $env:ProgramData
runas.exe /user:$env:COMPUTERNAME\FL99_Verifier "powershell.exe -NoProfile"
runas.exe /user:$env:COMPUTERNAME\FL99_Rehearsal "powershell.exe -NoProfile"
# For Commit and Duplicate only, instead of the rehearsal writer:
# runas.exe /user:$env:COMPUTERNAME\FL99_Commit "powershell.exe -NoProfile"
```

In **both** new shells choose one row from the table below. Set the same three values in each window. Use a fresh run ID for a new attempt. Keep Commit and Duplicate on the same run ID.

```powershell
whoami.exe
$runner = "$env:ProgramData\FareLang99-WIP\checks\Test-Fixture.ps1"
$case = @{ Scenario='Transit'; Instance='SQLEXPRESS'; Run='01' }
& $runner @case -Action Audit
```

Review [effective permissions](audit-fixture.sql), Windows tokens and login names. Stop on unexpected rights. When both databases exist on the same instance, verify that each writer is rejected by the opposite database. A missing database or unrelated connectivity failure is inconclusive.

```powershell
# Writer window only
$other = if ($env:USERNAME -eq 'FL99_Commit') { 'FareLang99_Rehearsal' } else { 'FareLang99_CommitTest' }
sqlcmd.exe -S "lpc:.\$($case.Instance)" -E -d $other -b -Q 'SELECT DB_NAME()'
if ($LASTEXITCODE -eq 0) { throw 'Cross-target access' }
```

Before a transfer, check memory with the setup login on that instance. Sample repeatedly. Hold for sustained recovery if SQL reports low memory, queued requests or a collapsing grant pool. Avoid concurrent activity.

```powershell
$instance = 'SQLEXPRESS' # match the selected case
sqlcmd.exe -S "lpc:.\$instance" -E -d master -b -Q "SELECT process_physical_memory_low, available_memory_kb/1024 AS grant_MB, waiter_count FROM sys.dm_os_process_memory CROSS JOIN sys.dm_exec_query_resource_semaphores WHERE resource_semaphore_id=0"
```

Run these **separately** in order. Inspect each result before continuing. Never retry a failed or ambiguous run automatically.

1. Verifier: `& $runner @case -Action Before`. Require successful sqlcmd, correct counts and hash matching this lab's schema-only report (or the proven committed report for Duplicate).
2. Writer: `& $runner @case -Action Run`. Enter only the local PostgreSQL reader password privately. Preserve sanitized console output and the printed importer exit code. Do not run twice.
3. Verifier: `& $runner @case -Action After` after the child exits, including on error. Keep the report even if verification fails. Compare actual counter values and schema details. A failed run that never reached a checkpoint cannot demonstrate its intended failure.

[Test-Fixture.ps1](Test-Fixture.ps1) sets only the child's `FARELANG_FIXTURE_SOURCE` (Npgsql on loopback), `FARELANG_FIXTURE_ROUTE_IDS_FILE` (staged manifest) and either `FARELANG_REHEARSAL_TARGET` or `FARELANG_FIXTURE_COMMIT_TARGET` (local integrated security). The reader secret exists briefly in process memory and the child environment. Never print these settings. Reports use `sqlcmd -I -b -w 65535 -y 0` with `Phase=before`, `rollback` or `committed` and unique names under `%ProgramData%\FareLang99-WIP\reports`. Compare reports from the same lab and client version.

| Pending test | Scenario / example instance | Importer arguments and required evidence |
|---|---|---|
| E.4.1 | Transit / SQLEXPRESS | `--rehearse-transit-failure`. Stage 65 Routes and 65 Trips, reach checkpoint before identities, injected exception, exit 1, rollback acknowledged, both flags false and identical reports. |
| E.4.2 | Identity / FL99ID | `--rehearse-failure`. Checkpoint after both identity copies, exit 1, rollback acknowledgement. Report both counters even on error 51004. |
| E.4.3 | Full / FL99FULL | No arguments. Verify all fields of 535 rows, both views and identity headroom. Exit 0 with rollback and identical reports for an unchanged result. |
| E.4.4 | Commit / SQLEXPRESS | `--commit-fixture`. Exit 0 and explicit commit acknowledgement. Require 535 rows, correct views, absent control, safe counters and unchanged schema/history. |
| E.4.5 | Duplicate / SQLEXPRESS | Same `--commit-fixture` only after confirmed success. Exit 1 at the nonempty-target check, rollback acknowledgement, identical committed reports before and after. |

**Identity drift is a changed target even with zero rows.** Preserve both last values and retire that target. Do not reseed, truncate, drop or recreate it. A fresh rehearsal must use the exact guarded name on another isolated instance or lab. Stop on an unknown transaction outcome and reconcile independently.

### Prior incident and results to return

The original E.4.1 run ended with `SQL Server error -2. Check the target schema and permissions.` Exit 1 followed rollback acknowledgement, with no intentional checkpoint. SQL Server recorded RESOURCE_SEMAPHORE waits of 25,005 ms on key validation and 29,986 ms on Routes bulk copy. The independent rollback report matched the baseline exactly (see [incident and hash](../../../docs/REV-02.04.md)). Transit now has a 120-second per-table bulk timeout and timing logs. Other modes and preflight timeouts are unchanged. The later E.4.1 LocalDB retry passed. See the transfer report for the separate restricted-instance requirements.

Return the branch SHA, schema pin, runtime hash, versions, scenario, row counts, exit codes, sanitized timing and checkpoint messages, transaction acknowledgement, identity values, report hashes and any mismatch. Keep raw reports, login tokens, machine names, paths, credentials and original data private. The portable helper scripts still need live validation.
