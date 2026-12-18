# BE-09 and BE-10 · Fare administration

**Scope** · The site reads effective rates from the published version with the latest applicable Manila date. Drafts share one slot across administrators. Test publication on an isolated writable database with disposable credentials.

## Historical PostgreSQL deployment

1. Use the [matching PostgreSQL checkout](https://github.com/Lanceace5432/FareLang/tree/adccd259aea07e787cda3ee42f42123aa8d78888) for these historical steps. Review the [audit-table migration](../archive/postgresql/Migrations/20261214175901_RecordFarePublications.cs) and the deployment backup. The shared database intentionally omits the older ticket migration. Generate SQL for just the range `20261213074321_FareMatrixDrafts` to `20261214175901_RecordFarePublications` there. See the [SQL Server setup](REV-02.02.md) for local development.
2. Keep the new audit table private. The administrator backend needs SELECT and INSERT on it in addition to draft write access. Do not grant public clients direct table access. Leave administrator credentials unset on a read-only preview.
3. Existing published versions keep their original numbers and dates. History identifies records created before the audit table without inventing a publisher. The separate table allows earlier public readers to keep working.

## Use the administrator pages

- Sign in and select **Edit fare matrix** on either vehicle’s fare board, or choose **Manage published fares** from `/Admin`. Review both vehicle rates and enter a source, change note and effective date after all published or scheduled versions.
- **Compare rates** shows the current and proposed regular and discounted fares at 4, 7 and 10 km. Use **Save draft** and reopen the editor to confirm persistence. Changes in another session invalidate the previous revision.
- **Review saved draft** displays the stored values. Unsaved edits cannot be published. Check the confirmation box only after validating the source, all rates and the date. **Publish saved rates** permanently promotes this draft and saves the signed-in identity and UTC timestamp in one database transaction. A date that has already arrived in Manila activates the rates immediately.
- In **Publication history**, use **Check map fares** to see the effective version in the calculator. Online maps check every 30 seconds while visible and when the rider returns to the tab. A new effective version recalculates the selected trip and updates the saved fares for offline use. Offline maps show the saved version until they reconnect.
- **Restore into a new draft** copies the selected publication's rates and source. Choose a new date and state the reason. An existing draft must be completed or discarded first. Restoring by itself leaves the effective rates unchanged.

## Release checks

Run `dotnet test FareLang/FareLang.slnx -c Release`. Check administrator sign-in, anti-forgery, comparison, persistence, revision conflicts, publication confirmation, history and restore. Confirm that quotes, route snapshots and public tables still share one applicable version immediately before and after midnight in Manila. The [fare guide audit](fare-matrix-audit.md) records the reference rates for version 1 only.

If the application must roll back, retain the audit rows and roll back the web build. To correct published rates, restore the intended version into a draft, document the new effective date and recheck it before publication.
