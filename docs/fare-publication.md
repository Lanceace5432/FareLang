# BE-09 and BE-10 · Fare administration

**Scope** · The site reads effective rates from the published version with the latest applicable Manila date. Drafts share one slot across administrators. The public preview uses read-only credentials. Test publication on an isolated writable database with disposable credentials.

## Before deploying

1. Review the [audit-table migration](../FareLang/FareLang/Migrations/20261214175901_RecordFarePublications.cs) and the deployment backup. For a fresh isolated database the owner can run `--migrate`. The shared database intentionally omits the older ticket migration. Generate SQL for just the range `20261213074321_FareMatrixDrafts` to `20261214175901_RecordFarePublications` there. The web process never migrates at startup.
2. Keep the new audit table private. The administrator backend needs SELECT and INSERT on it in addition to draft write access. Do not grant public clients direct table access. Leave administrator credentials unset on a read-only preview.
3. Existing published versions keep their original numbers and dates. History identifies records created before the audit table without inventing a publisher. The separate table allows earlier public readers to keep working.

## Use the administrator pages

- Sign in at `/Admin` and select **Manage published fares**. Enter both vehicle rates, a source, a change note and an effective date after all published or scheduled versions.
- **Compare rates** shows the current and proposed regular and discounted fares at 4, 7 and 10 km. Use **Save draft** and reopen the editor to confirm persistence. Changes in another session invalidate the previous revision.
- **Review saved draft** displays the stored values. Unsaved edits cannot be published. Check the confirmation box only after validating the source, all rates and the date. **Publish saved rates** permanently promotes this draft and saves the signed-in identity and UTC timestamp in one database transaction. A date that has already arrived in Manila activates the rates immediately.
- **Publication history** separates scheduled, effective and superseded versions. **Restore into a new draft** copies the selected publication's rates and source. Choose a new date and state the reason. An existing draft must be completed or discarded first. Restoring by itself leaves the effective rates unchanged.

## Release checks

Run `dotnet test FareLang/FareLang.slnx -c Release`. Check administrator sign-in, anti-forgery, comparison, persistence, revision conflicts, publication confirmation, history and restore. Confirm that quotes, route snapshots and public tables still share one applicable version immediately before and after midnight in Manila. The [fare guide audit](fare-matrix-audit.md) records the reference rates for version 1 only.

If the application must roll back, retain the audit rows and roll back the web build. To correct published rates, restore the intended version into a draft, document the new effective date and recheck it before publication.
