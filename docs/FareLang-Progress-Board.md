# FareLang progress board

**15 of 22 cards done (68%) · 7 in review · 5 open P0 cards**

15 December 2026 · [GitHub Project 4](https://github.com/users/Lanceace5432/projects/4) · Owner @Lanceace5432

**Next up — confirm the service under BE-19 and collect independent distance evidence under BE-20.** Both block BE-04 sign-off. The [review guide](pilot-review.md) explains how to inspect the 26 draft estimates in Supabase.

## Progress by priority

| Priority | In review | In progress | Ready | Backlog | Done |
|---|---|---|---|---|---|
| P0 | BE-04, BE-14, BE-16, BE-19, BE-20 | — | — | — | BE-01, BE-02, BE-03, BE-05, BE-06, BE-07, BE-13, BE-15, BE-17, BE-18 |
| P1 | BE-12, BE-22 | — | — | — | BE-08, BE-09, BE-10, BE-11, BE-21 |
| Total | 7 | 0 | 0 | 0 | 15 |

15 December 2026 · All 22 GitHub Project 4 cards are assigned to @Lanceace5432. [Live release](https://farelang.vercel.app/Calculator) · [QA results](qa-2026-12-15.md) · [Route evidence audit](pilot-evidence-audit.md)

## Review queue · 15 December 2026

[PR #35](https://github.com/Lanceace5432/FareLang/pull/35) is live on both hosts at 4656af0. It adds conditional mapped estimates to the 157 pilot journeys. The seven changes below were tested together in a separate local checkout. They are proposed for stable.

| Card | Ready for review | Remaining acceptance |
|---|---|---|
| [BE-19 · #37](https://github.com/Lanceace5432/FareLang/pull/37) | Directional service evidence and platform notices | Dated operator, platform, gap and vehicle-class confirmation |
| [BE-20 · #39](https://github.com/Lanceace5432/FareLang/pull/39) | Clipped paths, saved offline drawing and 157 geometry checks | Independent measurements and totals |
| [BE-12 · #36](https://github.com/Lanceace5432/FareLang/pull/36) | Four private handoffs and hotline fallback | LTFRB returned HTTP 403 |
| [BE-22 · #38](https://github.com/Lanceace5432/FareLang/pull/38) | 65 preview directions, 46 map estimates, 19 without estimates, 12 held separately | Service approvals before expanding pricing |
| [BE-04 · #42](https://github.com/Lanceace5432/FareLang/pull/42) | Audited general fares and per-stop guide | BE-19 and BE-20 sign-off |
| [BE-14 · #41](https://github.com/Lanceace5432/FareLang/pull/41) | Secure cookies and cache controls, isolated HTTPS checks | Live authenticated verification after rollout |
| [BE-16 · #40](https://github.com/Lanceace5432/FareLang/pull/40) | Recovery after interrupted refresh | Physical phone test |

Combined checks passed 233 Release .NET tests and 36 Node tests. Desktop Chrome and Pixel 7 emulation passed both directions, wrong-platform rejection, offline recovery and switching across all six batches. Private fixtures exercised all three confidence categories. The public matrix comparison matched 200 guide amounts and 314 planning prices. No synthetic data entered production.

## P0 · Pilot review

- [x] **BE-06** Map and browser work complete. Commit a49dc12 merges stable into BE-06 and preserves both pilot checks in the README.
- [x] The earlier release passed 216 .NET and 17 Node tests. Both the pinned map comparison and the CSV check passed all 157 journeys on the deployed site.
- [ ] **BE-04 · In review** [#27](https://github.com/Lanceace5432/FareLang/pull/27) merged. The [import and pilot view](BE-04.md) are installed and verified. Do not repeat installation. Record independently checked kilometers for each direction and confirm service and vehicle eligibility before pricing.
- [x] **BE-05 · Pilot matching complete** [#29](https://github.com/Lanceace5432/FareLang/pull/29) merged. The [CSV comparison](BE-05.md) passed against the database-backed local API on 14 December. All 25 stops and 157 directed journeys matched the original export. Distances and fares were correctly null. Priced journeys still depend on BE-04 evidence.

## P0 · Deploy and verify

- [ ] **BE-14** Render and Vercel serve 4656af0. The [preview API](https://farelang.vercel.app/api/routes) returns 157 database journeys. The runtime is read-only. Authenticated administrator sessions were tested on isolated PostgreSQL and remain pending on an administrator-enabled deployment.
- [ ] **BE-16** Mobile emulation passed. [Repeat the outage and recovery test on a physical phone](BE-16.md).

## P1 · Complete administrator and reporting flows

- [x] **BE-08** All [200 amounts](fare-matrix-audit.md) matched the two LTFRB fare guides. Both deployed 7 km quote examples passed.
- [x] **BE-09** Validated saved drafts, previews, revision conflicts and public rate isolation.
- [x] **BE-10** Tested [confirmed publication, history and restore](fare-publication.md) on isolated PostgreSQL. Applied the audit migration without publishing live fares.
- [ ] **BE-12** Both links reached LTFRB without trip data or a referrer. Confirm the form loads after the external HTTP 403 response.

## Pricing and wider coverage

- [x] **BE-17** Installed the private review tables and reviewed view. Drafts are hidden and the legacy view is unchanged.
- [x] **BE-18** Staged [26 platform estimates](pilot-geometry.md). The estimated platform-to-platform totals are 11.997 km outbound and 11.473 km on return. No readings are approved.
- [ ] **BE-19** Check current service, exact platforms, operator and air-conditioned Modern or electric eligibility in both directions. Investigate the 6.391 km return gap from PITX to R. Layug.
- [ ] **BE-20** Collect 14 outbound and 12 return measurements with independent totals. Check the [BE-04 worksheet](BE-04.md#check-distance-evidence) and validate both prices against the published matrix after eligibility review.
- [x] **BE-21** Deployed separate status indicators for stop matching, distance and vehicle eligibility. The manual estimate link returns after an offline reload and reconnection.
- [ ] **BE-22** [Six batches](coverage-plan.md) fit 65 imported patterns and 26,971 candidate pairs. All 12 held patterns were reviewed separately. Verify each service before extending fares.

## Release decision

- [ ] Review test results, deployment, administrator workflows and remaining pricing limitations before opening a stable-to-main PR. Keep drafts #23 and #26 outside this merge sequence.
