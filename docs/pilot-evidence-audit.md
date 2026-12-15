# Lawton–PITX evidence review

**15 December 2026 · BE-19 and BE-20 remain open.** The service has a documented history. The sources below do not establish today's operator, vehicle class, exact platform sequence or independently measured kilometers in either direction. Keep the 26 map readings in draft. All 157 journeys have separate planning estimates and no approved route fares.

## What the second check established

The [live feed](https://farelang.vercel.app/api/routes) returned **0 of 157** journeys with verified distance and **0 of 157** with confirmed fare eligibility. All 91 outbound and 66 inbound pairs matched the pinned stop sequences. The private preview matched the public distance, eligibility and fare fields for every pair. This checks the implementation only.

The supplied Traditional and Modern PDFs match the two [audited LTFRB guides](fare-matrix-audit.md) by SHA-256. All 200 amounts in the new regular and discounted columns agreed with both the test fixture and the live calculator tables at 1–50 km. The Modern title limits the class to air-conditioned modern and electric PUJs. Neither sheet specifies an operator, line, platform, service date or route mileage. A matrix effective date identifies a rate change.

| Additional source | Finding | Consequence |
|---|---|---|
| [GIZ field survey, §3.2](https://changing-transport.org/wp-content/uploads/2019-11_GIZ_Jeepney-Modernisation_Early-Evaluation_final.pdf#page=19) and [Table A.1, NCR row 4](https://changing-transport.org/wp-content/uploads/2019-11_GIZ_Jeepney-Modernisation_Early-Evaluation_final.pdf#page=33) | The 2019 study describes onboard GPS collection and records operational Lawton–PITX service under Ecodyip Inc. (DyipKo). | The published report lacks raw readings for these platforms. Its operational flag describes 2019. |
| [BusinessMirror, July 2018](https://businessmirror.com.ph/2018/07/20/mahindra-turns-over-100-modern-jeepneys-to-transport-group/) and [Inquirer, July 2018](https://motioncars.inquirer.net/55418/ecodyip-invests-p2b-mahindra-puvs/) | EcoDyip acquired air-conditioned diesel vehicles. | The fleet history supports an air-conditioned candidate. The brand alone cannot establish electric propulsion or a current dispatch. |
| TRIPKO reports for [Lawton → PITX](https://www.tripko.com.ph/post/new-hm-transport-p2p-route-alabang-town-center-to-bgc) and [PITX → Lawton](https://www.tripko.com.ph/post/a-smart-ride-experience-with-dotr-1), updated July 2021 | The payment provider references both directions. | Neither report identifies the full stop sequence, cumulative readings or current fare class. |
| Cualbondi [outbound](https://cualbondi.com/ph/r/w9279677/modern-jeepney-312-lawton-pitx/) and [return](https://cualbondi.com/ph/r/w9279638/modern-jeepney-312-pitx-lawton/) | The 12.0 and 11.4 km listings point to the same OSM relations as the two draft trips. | These are duplicate map sources. The review tool rejects the known mirror links as measurement evidence. A reviewer must still check the provenance of other sources. |

### Route 312 needs separate treatment

The [BusMaps listing for EcoDyip route 312](https://busmaps.com/fil/philippines/public_transit-line-312-237387592-3926446738) shows 34 stops from the National Museum to PITX via Macapagal and Seaside. The pilot starts at Plaza Lawton and has 14 outbound visits. The [Metro Manila GTFS catalog](https://busmaps.com/fil/philippines/LTFRB-Philippines/metro-manila) lists a 4 December 2026 dataset update. That date concerns a timetable. It cannot establish an actual dispatch, vehicle class or platform mileage.

Keep this listing in the operator reconciliation notes. It cannot supply the primary service record, either mileage source, or missing stops on the return. The discrepancy alone does not establish whether the pilot was rerouted or discontinued.

### Request for current records

The [PITX contact page](https://pitx.ph/contact-us/) lists customer service at customerservice@pitx.com.ph. The following request is ready to accompany the [blank field sheet](pilot-review.md#collect-directional-records). No message has been sent.

> Could you confirm which operator currently runs the Plaza Lawton–PITX modern jeepney service in each direction, including any variants via Mabini? Please provide the effective date, route authority, vehicle class, applicable fare guide, boarding and arrival bays, and the authorized sequence of stops with cumulative kilometers and a separately measured end-to-end total if available. Does the southbound trip serve the U.S. Embassy and both World Trade Center stops? Which stations are served between PITX and R. Layug on the way to Lawton? If a route has changed or ceased operating, please include the date and the current alternative. We only need route and service information, with no driver or passenger details.

## BE-19 · Service and vehicle

| Evidence checked | What it establishes | What remains uncertain |
|---|---|---|
| [PITX transport page](https://pitx.ph/passengers-guide/transport/) and [directions to PITX](https://pitx.ph/passengers-guide/transport/how-to-get-to-pitx/), accessed 15 December 2026 | PITX lists DyipKo as a modern jeepney serving Lawton via Mabini. The gate table mentions both DyipKo and Cher for Lawton at Gate 7. | The listing has no clear effective date. A gate number alone cannot identify either mapped platform. |
| [PITX Routes Guide](https://pitx.ph/routes-guide/), accessed 15 December 2026 | The guide lists modern jeepney departures at Gates 7 and 8. The displayed route list contains no Lawton entry. | This discrepancy needs a dated dispatch record. Absence from the list alone cannot establish cancellation. |
| [BusinessMirror, 2 July 2020](https://businessmirror.com.ph/2020/07/02/commuting-safely-in-the-time-of-covid-19/) and [TRIPKO, updated 14 July 2021](https://www.tripko.com.ph/post/a-smart-ride-experience-with-dotr-1) | The first report associates EcoDyip with DyipKo vehicles on PITX–Lawton. The payment provider documents a DyipKo ride from PITX to Lawton. | The map's EcoDyip name and PITX's DyipKo name are historically consistent. Neither source identifies the current franchise holder or today's vehicles. |
| [LTFRB Metro Manila route list, July 2022, page 5](https://ltfrb.gov.ph/wp-content/uploads/2022/07/Metro-Manila-End-of-SCP-3-Operations_List-of-Routes.pdf#page=5) | Row 30 includes PITX–Lawton in the service contracting program's historical list. | It supplies no current dispatch confirmation, platform mileage or direction-specific schedule. |
| LTFRB general guides for [air-conditioned](https://ltfrb.gov.ph/wp-content/uploads/2024/11/Fare-Guide_Modernized-Aircon-Provisional-Fare-Increase_08Oct2023.pdf) and [non-air-conditioned](https://ltfrb.gov.ph/wp-content/uploads/2024/11/Fare-Guide_Modernized-Non-Aircon-Provisional-Fare-Increase_08Oct2023.pdf) modern and electric vehicles, effective 8 October 2023 | LTFRB has distinguished vehicle categories within modern services. | A generic Modern label cannot identify the applicable category. These historical guides cannot authorize current fares. |

**Needed for approval.** Obtain dated dispatch or operator records for each direction, including route authority, current operator, actual path, boarding and alighting points and applicable vehicle class. Reconcile the vehicle with a current authorized fare matrix. Record evidence links, reviewer, effective date and expiry in the [private review workflow](pilot-review.md). Check separately for mixed fleets or variants.

## BE-20 · Platforms and distance

The [outbound](https://github.com/ParaOrg/Para/blob/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1/r9279677.json) and [return](https://github.com/ParaOrg/Para/blob/6b5af128d531912a36c6cef96f601af74d0192a2/public/data/osm-routes/v1/r9279638.json) records both identify EcoDyip, reference 3207 and vehicle kind jeepney. The two records were last edited on 11 September 2026 and extracted on 6 December 2026. Those dates describe the map. Neither is a service inspection date.

| Trip | Boarding → alighting | Draft estimate | Priority field check |
|---|---|---:|---|
| MJ_TR_9279677 · 14 visits | Plaza Lawton `S_91CCE5D094CE` → PITX `S_1ED20FFCC505` | 11.997 km | Confirm the outbound alignment via U.S. Embassy and World Trade Center. The PITX label “via Mabini” alone cannot identify this path. |
| MJ_TR_9279638 · 12 visits | PITX `S_20A62E9B0A1B` → Plaza Lawton `S_91CCE5D094CE` | 11.473 km | The first mapped leg reaches R. Layug after an estimated 6.391 km. Check for omitted stops or a different path before accepting the sequence. Several later stops are on Mabini. |

The platform IDs and order match the [owner's import](BE-04.md). The two PITX IDs differ. The [map projections](pilot-geometry.md) and imported stop coordinates share a source, so they cannot independently verify each other. The full return line is 11.474 km before trimming terminal offsets. Neither value is a measured fare distance.

The local reports dated 13 December 2026 also lack pilot mileage. The ZIP estimates connect historical `LTFRB_PUJ` stops by straight lines. The sample CSV and Google route workbook's example evidence concern trip 725698, a different service. No independent stop-by-stop readings or directional totals for the pilot were found in those files or the public sources reviewed.

**Needed for approval.** Obtain a dated operator mileage sheet or surveyed route trace with a reading at each actual platform. Keep the original readings and an independent end-to-end measurement for each direction. Normalize each series to zero at boarding, check all intermediate readings for increasing distance, then compare the final reading against the independent total. Investigate discrepancies and any missing or changed stops before updating the trip fingerprint or approving evidence. Do not interpolate missing visits from the draft.

Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright) via Para, [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/).
