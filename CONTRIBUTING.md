# Contributing to FareLang

| Branch | Purpose | PR target |
| --- | --- | --- |
| `feature/107-offline-map` or another short-lived branch | One change, starting from the latest `revision` | `revision` |
| `revision` | Integrate changes and test them together | `main` after release review |
| `main` | Default branch and latest reviewed release | — |

Keep both `revision` and `main`. Use pull requests for changes to either branch. Never force-push to them.

## Start a change

Use `<type>/<issue>-<short-description>` with lowercase words separated by hyphens. Choose `feature`, `fix`, `docs`, `test` or `chore`. For example, for a fix to issue #107, start with a clean working tree and run

```sh
git fetch --prune origin
git switch --no-track -c fix/107-retry-offline-map origin/revision
```

Make focused commits that describe what changed. After committing, push with `git push -u origin HEAD`. In GitHub, choose **revision** as the base branch. Link the issue, describe what you verified and note any gaps. Use commit permalinks for evidence so links still work after branch cleanup.

## Review and clean up

Review the diff with a teammate and run the relevant [tests in the README](README.md#run-the-tests). Report the results, including failures and any manual checks. Keep credentials and local data out of commits and screenshots.

Use a merge commit to preserve the branch history. After merging, check that no other open PR uses the branch and that its latest commit is in `revision`. Delete the finished branch on GitHub. To clean up the example branch locally, run

```sh
git switch revision
git pull --ff-only origin revision
git fetch --prune origin
git branch -d fix/107-retry-offline-map
```

If Git refuses, check for unmerged work or another checkout.

## Release

Review the [changes since the last release](https://github.com/Lanceace5432/FareLang/compare/main...revision). Test the integrated commit, including the rider and admin workflows. Open a PR from this repository's `revision` into `main` with the tested commit, included PRs and results. Recheck any changes added during review. Merge after review and keep `revision` for the next cycle.

The **Branch policy** check reports a wrong release source or PR target and warns about older naming styles. Reviewers still need to check the result before merging.
