# Administrator workflow checks

Run `dotnet test FareLang/FareLang.Tests --filter FullyQualifiedName~AdminAccessTests` from the repository root. The tests use an isolated SQLite database with generated credentials and cover redirects, validation, anti-forgery protection, stale writes, confirmed publication, restore and sign-out.

## Browser verification

Chrome used a disposable SQLite instance with synthetic rates and a test account. The phone viewport was emulated. Use a disposable backend database for reproduction because these steps publish rates. The Frontend profile deliberately disables authentication.

| Viewport | Sign-in | Management | Confirmation | History |
| --- | --- | --- | --- | --- |
| 390 × 844 | [Login](login-390.png) | [Editor](manage-390.png) | [Save](save-390.png) | [History](history-390.png) |
| 1440 × 900 | [Login](login-1440.png) | [Editor](manage-1440.png) | [Save](save-1440.png) | [History](history-1440.png) |

Both viewports passed these checks.

1. Submit an incorrect password and check the generic error. Sign in with an authorized test account. Open Manage published fares from the account page.
2. Open the same edit form twice. Enter a valid source and change note. Confirm the rates and date and choose Save changes. Check the success notice and the new history entry.
3. Submit the older tab. Check that it offers Reload latest rates and cannot overwrite the publication.
4. Restore a version with a later date and a reason. Confirm that this creates a draft. Edit the Modern base rate, compare rates and save the draft. Open Review saved draft, return to the editor and discard it. Check the confirmation. The HTTP tests also exercise confirmed publication of a saved revision.
5. Open the account page and sign out. Check the redirect to login. Check that the login, editor, save and history screens fit the viewport without horizontal page scrolling.

The development-only design preview has no link from the administrator dashboard. Account applications and approval actions are removed. Previously approved administrators can still sign in.
