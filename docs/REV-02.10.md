# Verify a fresh SQL Server setup on a second machine

[REV-02.10 · #119](https://github.com/Lanceace5432/FareLang/issues/119) · [Backend setup](../README.md#set-up-the-backend) · [Migration guide](REV-02.02.md) · [Read-only SSMS check](verify-second-machine.sql)

**Independent run pending.** Use another developer’s Windows PC or a clean Windows VM. A second folder or SQL instance on the original laptop can rehearse these steps. Only an independent run can complete #119.

## 1. Start clean

- [ ] Use a new checkout and a **new, empty local sample database**. Leave import targets and existing development databases untouched. Use Windows Authentication and the receiving developer’s own configuration. Never copy database files, User Secrets or credentials between machines.
- [ ] Check Git, PowerShell 7, the .NET 10 SDK or later with the .NET and ASP.NET Core 10 runtimes, SQL Server 2019 or later (compatibility level 130 or higher) and SSMS. Record the commit and versions below.
- [ ] Follow the [clean build instructions](../README.md#build-from-a-clean-checkout). Before merge, substitute `rev-02-10-second-machine-setup` for `revision` in the clone command. After merge, use `revision`. Run these checks from the repo root.

```powershell
git rev-parse HEAD
git status --short
$PSVersionTable.PSVersion
dotnet --version
dotnet --list-runtimes
dotnet dev-certs https --check --trust
```

If the HTTPS certificate check fails, follow the [local certificate setup](../README.md#start-the-backend) before launching the app.

In SSMS, create an empty database with a unique name such as `FareLang119_Demo`. Update the instance and database below to match your selection. The certificate exception applies to local SQL Server only. Use the same PowerShell session throughout. If `FARELANG_SECRETS_DIR` is configured, check for overrides before continuing.

```powershell
$env:ConnectionStrings__FareLangSqlServer = 'Server=.\SQLEXPRESS;Database=FareLang119_Demo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --check-database
```

Run [verify-sql-server.sql](verify-sql-server.sql) in the selected SSMS database. **Stop if either name differs from the app output.** Record only whether they matched. Keep the server, database, administrator, cookies and revision tokens private.

Run this read-only query in the new database to record the instance type, version and compatibility level.

```sql
SELECT SERVERPROPERTY('Edition') AS Edition, SERVERPROPERTY('ProductVersion') AS ProductVersion,
       CASE WHEN SERVERPROPERTY('InstanceName') IS NULL THEN 'Default' ELSE 'Named' END AS InstanceType,
       compatibility_level
FROM sys.databases
WHERE name = DB_NAME();
```

## 2. Check both setup passes

Run the following command **once**, complete the first SSMS check, then run the same command again against the same database. Use the built-in sample seed only. No source export or transit import is needed.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https -- --migrate
```

After **each** pass, run [the schema script](verify-sql-server-schema.sql) in full, then [the sample check](verify-second-machine.sql) with `@ExpectDraft = 0`. Compare the ordered rows locally. Stop on a SQL error, changed IDs or unexpected counts.

| Checkpoint | Expected result |
|---|---|
| Migration history | One row for `20261217190243_InitialSqlServer` on both passes. |
| Sample data | One published v1 effective 28 September 2026, two rules, zero drafts and zero audit entries. Transit and review counts stay zero. |
| Rule values | Traditional ₱14.00 + ₱2.00/km and Modern ₱17.00 + ₱2.40/km beyond 4 km. The version and rule IDs remain unchanged. |

## 3. Save a draft and restart the app

Follow [administrator sign-in](../README.md#administrator-sign-in) on the new machine. The owner setup script requires PowerShell 7 and replaces local owner settings. Skip it if a working local account already exists. Start the [HTTPS backend](../README.md#start-the-backend) once from the same shell. If you already started it during account setup, continue with the quote.

```powershell
dotnet run --project FareLang/FareLang --no-build --launch-profile https
```

1. Open [Fare Quote](https://localhost:7044/FareQuote). Choose **Modern**, **Student**, **7 km**. Expect v1, ₱24.25 regular, ₱5.00 discount and **₱19.25 final**. The sample seed contains no trips, so use a manual quote.
2. Sign in at [Admin](https://localhost:7044/Admin) and open [Manage published fares](https://localhost:7044/Admin/FareMatrix/Manage). Enter the values below and choose **Save draft** once. Leave it unpublished.

| Field | Test value |
|---|---|
| Effective date | 1 January 2030 |
| Source | `Local setup check` |
| Change note | `Restart check 119` |
| Traditional base / per km | 16.00 / 2.50 |
| Modern base / per km | 20.00 / 3.00 |

3. In the SSMS query window, change the declaration in [the sample check](verify-second-machine.sql) to `DECLARE @ExpectDraft bit = 1;` and run the whole batch. Expect four rules across published v1 and draft v2, a nonempty draft revision and no publication audit. Keep the results for comparison. The script checks for a nonempty revision without displaying the token.
4. Stop the app with **Ctrl+C** and start it again with the same command. Sign in again, reopen the editor and compare the saved values without resubmitting. Rerun the draft check and compare all four rows, including IDs. Repeat the quote and confirm v1 still charges ₱19.25.

## Independent run record

Copy this table into the [issue](https://github.com/Lanceace5432/FareLang/issues/119) when the independent run is complete. Include a redacted SSMS result or a short comparison summary. Record any blocked step and coordinate setup instructions with [#95](https://github.com/Lanceace5432/FareLang/issues/95).

| Evidence | Second PC or clean VM |
|---|---|
| Date, commit and environment type | Pending |
| SDK, runtimes, PowerShell, SSMS and SQL Server edition/version, instance type and compatibility level | Pending |
| Clean build and matching app/SSMS target | Pending |
| Pass 1 and 2 migration/version/rule counts, same IDs and rates | Pending |
| Quote before and after restart, retained draft and zero audit entries | Pending |
| Missing steps, errors or corrections | Pending |

## Local rehearsal · 18 December 2026

On [`067b068`](https://github.com/Lanceace5432/FareLang/commit/067b0683eaabce49de437a2493e8857ad4ae0eb0), a fresh worktree on the original laptop built with zero warnings or errors. The environment used SDK 11.0.101, .NET and ASP.NET Core 10.0.16, SQL Server Express 17.0.1000.7 (named instance, compatibility 170) and Windows PowerShell 5.1. The default .NET tests passed 283/283 and JavaScript passed 41/41. SSMS 22 was installed. This rehearsal used `sqlcmd` for the SQL checks and a temporary process-only administrator for the HTTPS app.

- The app and SQL target matched. Two `--migrate` passes returned identical schema results and the same v1 and rule IDs. Both passes had one migration, one version, two rules and no publications.
- A new HTTPS process and fresh sign-in recovered the same draft revision, date, source, note and four fare amounts. The published quote stayed at ₱19.25. The draft stayed unpublished.
- A later instance version query timed out on its first connection and succeeded over local shared memory on retry.
- The read-only check rejected the wrong stage before and after saving. Test copies with incorrect expectations for the migration, note and rate also failed as expected.
