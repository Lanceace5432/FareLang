# REV-05 · GitHub and usability evidence

**[Start here for the #157 candidate and handoff to Andrey](adelaine/HANDOFF.md)**. Four new screenshots cover the revised login and single editor. The walkthrough below records the earlier interface.

[Issue #124](https://github.com/Lanceace5432/FareLang/issues/124) · 18 December 2026 · [Tested revision 067b068](https://github.com/Lanceace5432/FareLang/commit/067b0683eaabce49de437a2493e8857ad4ae0eb0)

**[Open the 1366 × 768 and 375 × 812 walkthrough](adelaine/README.md)** for ten verified rider captures, seven original administrator captures plus two [fare-limit checks](adelaine/README.md#integration-follow-up), keyboard behavior, input recovery and SQL counts. The rider path used the Frontend demo. The administrator path used the SQL Server application. Both passed at both widths. On the phone, the comparison table needs horizontal scrolling to see the entire Proposed column.

## Team evidence

The feature PRs below targeted `revision`. Each links a branch and its commits. The table records available evidence without signing off on anyone else's behalf.

| Contributor | Feature history | Walkthrough and follow-up |
| --- | --- | --- |
| adelaineentac | [#146 · rev-02-03-supabase-inventory](https://github.com/Lanceace5432/FareLang/pull/146/commits) · [issue-124-walkthrough](https://github.com/Lanceace5432/FareLang/commits/issue-124-walkthrough/) | [Rider and admin results](adelaine/README.md) at 1366 × 768 and 375 × 812. Recheck changed routes after integration. |
| rheacagil | [#156 · rev-05-rhea-ui-verification](https://github.com/Lanceace5432/FareLang/pull/156/commits) | [Rider demo](rhea/README.md) passed at 1440 × 900 and 390 × 844. Includes focus restoration and both guides. |
| dreinotfound | [#140 · rider-accessibility-105](https://github.com/Lanceace5432/FareLang/pull/140/commits) · [#158 · rev-03-sql-123](https://github.com/Lanceace5432/FareLang/pull/158/commits) | [Keyboard and responsive checks](../rev105/README.md) passed at 1440 × 900 and 390 × 844. The SQL pilot still needs the approved import. |
| Lanceace5432 | [#151 · rev-01-05-verification](https://github.com/Lanceace5432/FareLang/pull/151/commits) | [CLI and Test Explorer results](../REV-01.05.md) document automated tests. An individual UI path with viewport, result and follow-up is still needed. |

## Coverage and open dependencies

| Issue | Evidence available | Remaining work |
| --- | --- | --- |
| [#105](https://github.com/Lanceace5432/FareLang/issues/105) · closed | [Merged rider checks](../rev105/README.md) cover labels, keyboard navigation, field recovery and phone tabs. | Carry the checks forward to the integrated interface. |
| [#114](https://github.com/Lanceace5432/FareLang/issues/114) · open | [#157 workflow notes](https://github.com/Lanceace5432/FareLang/blob/b8242bbffb3ab74fde4b2c03c50cb100affe38c0/docs/rev90/checks.md) and [#158 pilot evidence](https://github.com/Lanceace5432/FareLang/blob/c3ad9a5af7c79311818e6e8496150590507c5f34/docs/rev123/README.md) cover parts of the regression suite. | Complete the integrated SQL app matrix at both widths, including offline reload, reconnection and unavailable data. |
| [#122](https://github.com/Lanceace5432/FareLang/issues/122) · open | The [tested paths](adelaine/README.md) returned to the calculator, editor or login without a dead end. | A complete role and route inventory and defect retests remain open. [#157](https://github.com/Lanceace5432/FareLang/pull/157) moves distance entry inline and retires standalone pages. Check current links against those changes. |
| [#123](https://github.com/Lanceace5432/FareLang/issues/123) · open | [#158](https://github.com/Lanceace5432/FareLang/pull/158) reports passing LocalDB pilot runs, [ten checkpoints](https://github.com/Lanceace5432/FareLang/blob/c3ad9a5af7c79311818e6e8496150590507c5f34/docs/rev123/results.txt), SSMS captures, publication, stale form recovery, restart and restore. Some draft operations used authenticated requests from Chrome. | Verify the integrated app with the approved [#120 import](https://github.com/Lanceace5432/FareLang/issues/120). |

**Additional administrative evidence.** [#160](https://github.com/Lanceace5432/FareLang/pull/160) verified draft updates, rejected edits, discard and repeated discard in SQL Server with fresh editor reads and SSMS. [#161](https://github.com/Lanceace5432/FareLang/pull/161) verified competing sessions using SQLite in memory. Neither is a browser walkthrough. [Earlier login and editor screenshots](https://github.com/Lanceace5432/FareLang/blob/b8242bbffb3ab74fde4b2c03c50cb100affe38c0/docs/rev106/README.md) used SQLite and an earlier UI.

## Git and release checks

- [Main history](https://github.com/Lanceace5432/FareLang/commits/main/) ended at `340c73d` after [#131](https://github.com/Lanceace5432/FareLang/pull/131). [Revision history](https://github.com/Lanceace5432/FareLang/commits/revision/) was 40 commits ahead at `067b068`. Review [the branch comparison](https://github.com/Lanceace5432/FareLang/compare/main...revision) again after integration. The final PR from `revision` to `main` awaits integrated testing and team review.
- GitHub reported a private repository. A signed-out GET to [the repository](https://github.com/Lanceace5432/FareLang) returned HTTP 404. The owner must decide on visibility after privacy review. Verify that the repository, history, PRs and screenshots open in a signed-out browser before submission.
- A limited scan of the fetched remote history covered 219 commits and 1,136 text blobs. It checked for private key headers, common token formats, credentials in URLs and password assignments. It found no confirmed live credential. History includes author contact metadata, an older SQLite database with sidecars and 80 binary blobs in total. Review the historical files, images, account metadata and PR attachments before any visibility change. This scan does not certify the repository for public release.
