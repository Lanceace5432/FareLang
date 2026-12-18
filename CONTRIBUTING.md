# Contributing to FareLang

Start a short-lived branch from `dev`. Open a pull request back to `dev`, even though GitHub defaults to `main`. After review, move the same change through testing, staging and release with a separate PR at each step.

| Pull request | What to check before merging |
| --- | --- |
| Topic branch → `dev` | Review the diff with a teammate. Link the issue and report relevant test results. |
| `dev` → `test` | Identify the candidate commit and run the [automated tests](README.md#run-the-tests). |
| `test` → `stage` | Verify the rider calculator, fare guides, offline recovery and administrator workflows. Record any failures. |
| `stage` → `release` | Rehearse setup and smoke-test the candidate with representative data. Resolve release blockers. |
| `release` → `main` | Review the [release diff](https://github.com/Lanceace5432/FareLang/compare/main...release), included PRs and test evidence. Confirm the candidate is ready. |

`main` is the default branch and holds reviewed releases. Keep all five branches after merging. Leave `revision` unchanged as a reference for earlier work. These branches organize reviews. They do not deploy the app.

## Move an existing checkout to dev

If you previously worked on `revision`, save any local edits first. From a clean checkout, run

```sh
git fetch origin
git switch dev
git pull --ff-only origin dev
```

If your work is already on a topic branch, keep it there. Choose `dev` as the PR base and check the **Files changed** tab for unexpected differences before review.

## Start a change

Use `<type>/<issue>-<short-description>` with lowercase words separated by hyphens. Choose `feature`, `fix`, `docs`, `qa` or `chore`. Use `qa/` for test changes because Git reserves the name `test` for the shared branch.

For example, start a fix for issue #107 from a clean working tree.

```sh
git fetch --prune origin
git switch --no-track -c fix/107-retry-offline-map origin/dev
```

Make focused commits. Push with `git push -u origin HEAD` and select **dev** as the PR base. Link evidence by commit so it remains available after branch cleanup. Keep credentials and local data out of commits and screenshots.

## Clean up the topic branch

After merging, verify that the latest topic commit is in `dev` and no open PR depends on the branch. Delete only the finished topic branch on GitHub. Clean up the example locally with

```sh
git switch dev
git pull --ff-only origin dev
git fetch --prune origin
git branch -d fix/107-retry-offline-map
```

If Git refuses, check for unmerged work or another checkout.

## Promote a candidate

Use a merge commit between shared branches so Git can track which changes have moved forward. Keep the source branch and never force-push a shared branch. Include the tested SHA, results and related PRs in each promotion. Recheck the diff if the source moves before merging. Send fixes through `dev` and repeat the affected checks.

The **Branch policy** check flags skipped steps, incorrect targets and promotions from forks. It warns about older topic names. Reviewers must check the result before merging.
