# FareLang
An application that helps Filipino commuters check the correct fare based on official LTFRB or LGU fare matrices.

**Public Transportation Fare Verification System — NCR Edition**

FareLang is an academic web application concept that helps commuters in the **National Capital Region (NCR), Philippines** verify jeepney fares. A commuter selects an origin and destination, chooses a jeepney type, and indicates any eligible passenger discount to see an estimated fare based on the project's verified LTFRB fare rules and the supplied NCR jeepney route data. Authorized administrators can keep those fare rules current by updating the fare matrix.

> **Project status:** Academic MVP / in development
> **Scope:** Traditional and Modern Jeepneys within NCR only
> **Important:** FareLang is an academic prototype. It is not an official LTFRB system or complaint channel. A report's **Sent** status means the configured email service accepted the message for delivery. It does not confirm that LTFRB received or acted on it.

---

## Contents

- [What FareLang does](#what-farelang-does)
- [System architecture](#system-architecture)
- [Project scaffold](#project-scaffold)
- [Key components and contracts](#key-components-and-contracts)
- [Domain model](#domain-model)
- [Fare matrix management](#fare-matrix-management)
- [Main application flows](#main-application-flows)
- [Cross-cutting concerns](#cross-cutting-concerns)
- [Technology plan](#technology-plan)
- [Getting started](#getting-started)
- [Configuration](#configuration)
- [Fare calculation notes](#fare-calculation-notes)
- [Testing plan](#testing-plan)
- [MVP scope](#mvp-scope)
- [Open decisions and development checklist](#open-decisions-and-development-checklist)
- [Reusing this document in the FSD](#reusing-this-document-in-the-fsd)
- [Project team](#project-team)

---

## What FareLang does

- **Interactive NCR map** — commuters select trip locations manually or use browser geolocation to set their origin.
- **Jeepney route matching** — selected locations are matched against the project's supplied NCR jeepney routes, stops, and distance data.
- **Fare verification** — fares are calculated for Traditional and Modern Jeepneys using the fare matrix version currently in effect.
- **Passenger discount** — a 20% discount is applied when Student, Senior Citizen, or PWD eligibility is selected.
- **Fare matrix reference** — a read-only view of the fare matrix currently in effect, with its effective date and source.
- **Fare matrix management** — authorized administrators can update the fare matrix by drafting new rates with an effective date and source, previewing the effect, and publishing a new version. Earlier versions are kept as history, and the calculator always uses the version in effect.
- **Fare issue reporting** — a report ticket is created for suspected overcharging, refused discounts, missing fare matrices, or other fare concerns, then emailed to a server-configured recipient.
- **Submission feedback** — each valid report receives a unique reference and shows its actual email status (`Sent` or `Failed`).

---

## System architecture

FareLang follows the **Model–View–Controller (MVC)** pattern, with application, domain, and infrastructure responsibilities kept in separate projects. ASP.NET Core MVC is the proposed implementation baseline. The FSD requires an MVC request model but does not prescribe a framework. Fare matrix management lives in a separate **Admin area** of the web project, protected by sign-in and a role check, so public commuter pages and administrator pages never share controllers.

### Context and component view

```mermaid
flowchart TD
    COM[Commuter]
    ADM[Fare Matrix Administrator]
    subgraph CLIENT[Browser]
        VIEW[Razor Views and UI]
        MAP[Map UI and JavaScript]
        GEO[Browser Geolocation]
    end
    subgraph WEB[Web Layer - FareLang.Web]
        CTRL[MVC Controllers]
        ADMINCTRL[Admin Area Controllers - sign-in and role check]
        VALID[Validation, Anti-forgery, Rate limiting]
    end
    subgraph APP[Application Layer - FareLang.Application]
        ROUTE[Route Matching Service]
        FARE[Fare Calculation Service]
        MATRIX[Fare Matrix Service]
        REPORT[Report Ticket Service]
    end
    subgraph DOMAIN[Domain Layer - FareLang.Domain]
        MODEL[Routes, Stops, Fare Matrix Versions, Fare Quotes, Report Tickets]
    end
    subgraph INFRA[Infrastructure Layer - FareLang.Infrastructure]
        ROUTEDATA[NCR Route Data Provider]
        MATRIXREPO[Fare Matrix Repository]
        STORE[(Ticket and Fare Matrix Database)]
        EMAIL[Email Sender]
    end
    RECIPIENT[Configured Email Recipient]
    MAPSERVICE[Map Tile Provider]

    COM --> VIEW
    ADM --> VIEW
    VIEW <--> MAP
    MAP --> GEO
    MAP <--> MAPSERVICE
    VIEW -->|HTTP GET / POST| CTRL
    VIEW -->|HTTP GET / POST, signed in| ADMINCTRL
    CTRL --> VALID
    ADMINCTRL --> VALID
    CTRL --> ROUTE
    CTRL --> FARE
    CTRL --> REPORT
    ADMINCTRL --> MATRIX
    ROUTE --> ROUTEDATA
    ROUTE --> MODEL
    FARE --> MATRIXREPO
    FARE --> MODEL
    MATRIX --> MATRIXREPO
    MATRIX --> MODEL
    MATRIXREPO --> STORE
    REPORT --> STORE
    REPORT --> EMAIL
    EMAIL --> RECIPIENT
```

### Layer responsibilities

| Layer | Project | Responsibility |
|---|---|---|
| **Presentation** | `FareLang.Web` (Views, `wwwroot`) | Displays the landing page, calculator, map, fare result, fare matrix, report form, and the administrator fare matrix screens. Handles map interaction and optional browser geolocation. |
| **Web / MVC** | `FareLang.Web` (Controllers, Areas/Admin, Models) | Handles HTTP requests, binds and validates form data, applies anti-forgery and rate-limit protection, and returns views or results. The Admin area enforces sign-in and the administrator role. |
| **Application** | `FareLang.Application` | Coordinates route matching, fare calculation, fare matrix drafting and publishing, report creation, email submission, and the retry workflow. Defines interfaces for everything infrastructure provides. |
| **Domain** | `FareLang.Domain` | Holds core concepts and rules: jeepney types, fare matrix versions, fare quotes, report tickets, and their status rules. Depends on nothing else. |
| **Infrastructure** | `FareLang.Infrastructure` | Implements the application interfaces: route dataset access, fare matrix persistence, ticket persistence, and email delivery. Replaceable without touching business logic. |

### Dependency rule

```mermaid
flowchart LR
    WEB[FareLang.Web] --> APP[FareLang.Application]
    APP --> DOM[FareLang.Domain]
    INF[FareLang.Infrastructure] --> APP
    INF --> DOM
    WEB -.->|composition root wires implementations| INF
```

Dependencies point inward toward the Domain. `Application` declares interfaces (for example `IEmailSender`) and `Infrastructure` implements them. `Web` is the composition root: it registers implementations in `Program.cs` through dependency injection. Controllers never touch files, databases, or SMTP directly.

---

## Project scaffold

This is the proposed repository scaffold. Add or rename files to match the implementation as it develops.

```text
FareLang/
├── FareLang.sln
├── README.md
├── .gitignore
├── src/
│   ├── FareLang.Web/
│   │   ├── Controllers/
│   │   │   ├── HomeController.cs            # Landing page
│   │   │   ├── CalculatorController.cs      # GET map form, POST calculation
│   │   │   ├── FareMatrixController.cs      # Public, read-only fare matrix in effect
│   │   │   └── ReportController.cs          # Create, submit, retry
│   │   ├── Areas/
│   │   │   └── Admin/                       # Authorized administrators only
│   │   │       ├── Controllers/
│   │   │       │   ├── AccountController.cs          # Administrator sign-in / sign-out
│   │   │       │   └── FareMatrixAdminController.cs  # History, edit draft, preview, publish, restore
│   │   │       ├── Models/
│   │   │       │   ├── FareMatrixEditModel.cs
│   │   │       │   ├── FareMatrixPreviewViewModel.cs
│   │   │       │   └── FareMatrixHistoryViewModel.cs
│   │   │       └── Views/
│   │   │           ├── Account/Login.cshtml
│   │   │           ├── FareMatrixAdmin/Index.cshtml    # Version in effect and history
│   │   │           ├── FareMatrixAdmin/Edit.cshtml     # Draft form
│   │   │           └── FareMatrixAdmin/Preview.cshtml  # Compare draft vs in effect, publish
│   │   ├── Models/                          # MVC view models and input models
│   │   │   ├── CalculatorInputModel.cs
│   │   │   ├── FareResultViewModel.cs
│   │   │   ├── ReportFormModel.cs
│   │   │   ├── ReportResultViewModel.cs
│   │   │   └── ErrorViewModel.cs
│   │   ├── Views/
│   │   │   ├── Home/Index.cshtml
│   │   │   ├── Calculator/Index.cshtml
│   │   │   ├── Calculator/Result.cshtml
│   │   │   ├── FareMatrix/Index.cshtml
│   │   │   ├── Report/Create.cshtml
│   │   │   ├── Report/Result.cshtml
│   │   │   └── Shared/_Layout.cshtml
│   │   ├── wwwroot/
│   │   │   ├── css/
│   │   │   ├── js/
│   │   │   │   ├── map.js                   # Map setup, NCR bounds, pin selection
│   │   │   │   ├── geolocation.js           # Optional origin from browser location
│   │   │   │   └── calculator.js            # Form wiring and client-side hints
│   │   │   ├── data/ncr-boundary.geojson    # NCR boundary used to restrict the map
│   │   │   └── images/
│   │   ├── appsettings.json
│   │   └── Program.cs                       # DI registration, auth, authorization policy, middleware, rate limiter
│   │
│   ├── FareLang.Application/
│   │   ├── Interfaces/
│   │   │   ├── IRouteMatchingService.cs
│   │   │   ├── IFareCalculationService.cs
│   │   │   ├── IFareMatrixService.cs        # Draft, preview, publish, restore, history
│   │   │   ├── IReportTicketService.cs
│   │   │   ├── IRouteDataProvider.cs
│   │   │   ├── IFareMatrixRepository.cs     # Read the version in effect; save drafts and published versions
│   │   │   ├── ITicketRepository.cs
│   │   │   └── IEmailSender.cs
│   │   ├── DTOs/
│   │   │   ├── RouteMatchResult.cs
│   │   │   ├── FareBreakdown.cs
│   │   │   ├── FareMatrixDraftInput.cs
│   │   │   ├── FareMatrixPreview.cs
│   │   │   ├── ReportSubmission.cs
│   │   │   └── ReportSubmissionResult.cs
│   │   └── Services/
│   │       ├── RouteMatchingService.cs
│   │       ├── FareCalculationService.cs
│   │       ├── FareMatrixService.cs
│   │       └── ReportTicketService.cs
│   │
│   ├── FareLang.Domain/
│   │   ├── Entities/
│   │   │   ├── JeepneyRoute.cs
│   │   │   ├── RouteStop.cs
│   │   │   ├── FareMatrixVersion.cs
│   │   │   └── ReportTicket.cs
│   │   ├── Models/
│   │   │   ├── FareRule.cs
│   │   │   ├── FareQuote.cs
│   │   │   └── GeoPoint.cs
│   │   └── Enums/
│   │       ├── JeepneyType.cs               # Traditional, Modern
│   │       ├── DiscountType.cs              # None, Student, SeniorCitizen, Pwd
│   │       ├── FareMatrixStatus.cs          # Draft, Published
│   │       ├── ReportType.cs                # Overcharging, RefusedDiscount, MissingFareMatrix, Other
│   │       └── EmailStatus.cs               # Sent, Failed
│   │
│   └── FareLang.Infrastructure/
│       ├── Data/
│       │   ├── Routes/ncr-jeepney-routes.json        # Team-supplied route, stop, distance data
│       │   └── FareRules/fare-matrix.seed.json       # Initial fare matrix, used once to create version 1
│       ├── RouteData/JsonRouteDataProvider.cs
│       ├── Identity/                                 # Administrator accounts, if ASP.NET Core Identity is chosen
│       ├── Persistence/
│       │   ├── FareLangDbContext.cs                  # If a relational provider is chosen
│       │   ├── FareMatrixRepository.cs
│       │   ├── FareMatrixSeeder.cs                   # Creates version 1 from the seed file on first run
│       │   └── TicketRepository.cs
│       └── Email/
│           ├── EmailOptions.cs
│           └── SmtpEmailSender.cs
│
└── tests/
    └── FareLang.Tests/
        ├── Domain/
        ├── Services/
        │   ├── FareCalculationServiceTests.cs
        │   ├── FareMatrixServiceTests.cs
        │   ├── RouteMatchingServiceTests.cs
        │   └── ReportTicketServiceTests.cs
        └── Web/
            ├── CalculatorControllerTests.cs
            └── FareMatrixAdminAuthorizationTests.cs
```

**Project responsibilities**

- `FareLang.Web` — MVC controllers, the Admin area, Razor Views, view models, static assets, and application startup.
- `FareLang.Application` — use-case services, DTOs, and interfaces for infrastructure operations.
- `FareLang.Domain` — core entities, value models, enums, and fare matrix, fare, and report rules.
- `FareLang.Infrastructure` — route dataset access, fare matrix and ticket persistence, administrator accounts, and email implementation.
- `FareLang.Tests` — automated tests for route matching, fare calculation, fare matrix management, and report workflows.

---

## Key components and contracts

| Component | Layer | Purpose | Depends on |
|---|---|---|---|
| `CalculatorController` | Web | Accepts origin, destination, jeepney type, and discount; validates NCR boundaries; returns a result or a useful error. | `IRouteMatchingService`, `IFareCalculationService` |
| `FareMatrixController` | Web | Shows the fare matrix version currently in effect to any visitor. Read-only. | `IFareMatrixRepository` |
| `FareMatrixAdminController` | Web (Admin area) | Lets signed-in administrators view history, edit a draft, preview it, publish it, or restore an earlier version as a new draft. | `IFareMatrixService` |
| `ReportController` | Web | Shows the report form (pre-filled from a fare result when available), submits reports, handles retry. | `IReportTicketService` |
| `RouteMatchingService` | Application | Matches the selected points to a supplied route and returns the route distance. Returns "no match" rather than inventing a distance. | `IRouteDataProvider` |
| `FareCalculationService` | Application | Loads the fare matrix version in effect, applies the base fare to the first 4 km, the succeeding-kilometer rate to the rest, then the 20% discount when eligible. Records the version used. | `IFareMatrixRepository` |
| `FareMatrixService` | Application | Validates and saves drafts, builds the draft-vs-in-effect preview, publishes drafts as new immutable versions, and restores earlier versions as new drafts. | `IFareMatrixRepository` |
| `ReportTicketService` | Application | Validates a report, generates a unique reference, saves the ticket, attempts the email, records `Sent` or `Failed`, and runs retries. | `ITicketRepository`, `IEmailSender` |
| `JsonRouteDataProvider` | Infrastructure | Reads the supplied NCR route, stop, and distance dataset. | Data files |
| `FareMatrixRepository` | Infrastructure | Stores fare matrix versions, returns the version in effect, and ensures a published version is never changed. | Database provider (TBD) |
| `FareMatrixSeeder` | Infrastructure | Creates version 1 from `fare-matrix.seed.json` when no versions exist yet. | Seed file, `IFareMatrixRepository` |
| `TicketRepository` | Infrastructure | Persists report tickets and their email status. | Database provider (TBD) |
| `SmtpEmailSender` | Infrastructure | Sends the report to the server-configured recipient. | `EmailOptions` |

Interfaces are defined in `FareLang.Application/Interfaces` so that each infrastructure piece can be swapped (for example, JSON data for a database, or SMTP for a transactional email provider) without changing business logic.

---

## Domain model

```mermaid
classDiagram
    class JeepneyRoute {
        +string Id
        +string Name
        +JeepneyType[] SupportedTypes
        +IReadOnlyList~RouteStop~ Stops
    }
    class RouteStop {
        +string Name
        +GeoPoint Location
        +decimal CumulativeDistanceKm
    }
    class FareMatrixVersion {
        +int VersionNumber
        +FareMatrixStatus Status
        +DateOnly EffectiveDate
        +string Source
        +string ChangeNote
        +string CreatedBy
        +DateTime CreatedAt
        +string PublishedBy
        +DateTime PublishedAt
        +IReadOnlyList~FareRule~ Rules
    }
    class FareRule {
        +JeepneyType Type
        +decimal BaseDistanceKm
        +decimal BaseFare
        +decimal PerSucceedingKm
        +decimal DiscountRate
    }
    class FareQuote {
        +int FareMatrixVersion
        +DateOnly FareMatrixEffectiveDate
        +decimal DistanceKm
        +decimal RegularFare
        +DiscountType Discount
        +decimal DiscountAmount
        +decimal FinalFare
    }
    class ReportTicket {
        +string Reference
        +ReportType Type
        +string Details
        +bool ConsentGiven
        +EmailStatus Status
        +DateTime CreatedAt
    }
    class JeepneyType {
        <<enumeration>>
        Traditional
        Modern
    }
    class DiscountType {
        <<enumeration>>
        None
        Student
        SeniorCitizen
        Pwd
    }
    class FareMatrixStatus {
        <<enumeration>>
        Draft
        Published
    }
    class EmailStatus {
        <<enumeration>>
        Sent
        Failed
    }
    JeepneyRoute "1" o-- "many" RouteStop
    FareMatrixVersion "1" o-- "many" FareRule
    FareMatrixVersion --> FareMatrixStatus
    FareRule --> JeepneyType
    FareQuote ..> FareMatrixVersion : priced with
    FareQuote --> DiscountType
    ReportTicket --> EmailStatus
```

The class and property names above are a starting point. Align them with the entities and data fields named in the FSD when implementing. `PublishedBy` and `PublishedAt` are empty while a version is still a draft.

---

## Fare matrix management

Fares change when new rates are issued, so the fare matrix is treated as data that administrators can update at runtime, not as constants in code.

### Who can do what

| Role | Access |
|---|---|
| **Commuter** (anyone) | View the fare matrix version currently in effect, with its effective date and source. Read-only. |
| **Fare matrix administrator** | Sign in, create or edit the draft, preview it, publish a new version, view version history, and restore an earlier version as a new draft. |

### What an administrator can change

| Field | Notes |
|---|---|
| Base fare, per jeepney type | Fare for the first 4 km. |
| Succeeding-kilometer rate, per jeepney type | Rate for each kilometer beyond the base distance. |
| Effective date | When the version starts being used. A future date is allowed so a fare change can be prepared ahead of time. |
| Source | Required. Where the rates come from, such as the LTFRB issuance being applied. |
| Change note | Required. A short reason for the change. |
| Rounding and partial-kilometer treatment | Stored with the version once the team confirms them (see [Fare calculation notes](#fare-calculation-notes)). |

The **4 km base distance** and the **20% discount rate** come from the FSD and are shown read-only. Changing them is a deliberate code or configuration change, not an everyday admin edit.

### Versioning rules

1. **Nothing is overwritten.** Every publish creates a new numbered version. Published versions are immutable and cannot be deleted, so the history stays trustworthy.
2. **Draft, then publish.** Edits happen on a draft. Only publishing makes a version available for calculations.
3. **One open draft at a time**, to avoid two administrators publishing conflicting changes.
4. **Version in effect** = the published version with the latest effective date that has already been reached (using Philippine time). A published version with a future effective date waits until that date.
5. **Restore, don't roll back.** Restoring an earlier version copies it into a new draft. Publishing that draft creates a new version, so the full history is preserved.
6. **Each calculation uses exactly one version**, and the fare result records the version number and effective date that priced it.
7. **No matrix, no guess.** If no version is in effect, the calculator shows that fares are currently unavailable instead of estimating.

### Validation rules

- Base fare and succeeding-kilometer rate are required for both jeepney types, numeric, and greater than zero.
- Effective date is required and must be later than the effective date of the latest published version.
- Source and change note are required.
- Amounts follow the currency precision confirmed by the team (see [Open decisions](#open-decisions-and-development-checklist)).
- Validation runs on the server for every save, preview, and publish. Client-side checks are conveniences only.

### Administrator screens

| Screen | Purpose |
|---|---|
| Sign-in | Authenticates an administrator. Anonymous visitors and signed-in users without the administrator role cannot reach any other admin screen. |
| Version history | Shows the version in effect, any scheduled versions, any open draft, and past versions with who published them and why. |
| Edit draft | Form for the editable fields above. Starts from the version in effect or from a restored version. |
| Preview and publish | Compares the draft against the version in effect for a few sample distances, including the 4 km base and longer trips, then asks for confirmation before publishing. |

Publishing is a single administrator action with a confirmation step. A two-person approval workflow is listed as an open decision.

---

## Main application flows

### 1. Calculate a jeepney fare

```mermaid
sequenceDiagram
    actor Commuter
    participant Browser
    participant MVC as Calculator Controller
    participant Route as Route Service
    participant Data as NCR Route Dataset
    participant Fare as Fare Service
    participant Matrix as Fare Matrix Repository

    Commuter->>Browser: Open calculator (GET)
    Browser-->>Commuter: Display NCR map
    opt User grants location permission
        Browser->>Browser: Set current location as origin
    end
    Commuter->>Browser: Select origin, destination, jeepney type, discount
    Browser->>MVC: Submit calculation (POST)
    MVC->>MVC: Validate input and NCR boundaries
    MVC->>Route: Match route and determine distance
    Route->>Data: Look up route / stops / distances
    Data-->>Route: Matching route and distance
    Route-->>MVC: Distance result
    MVC->>Fare: Calculate fare
    Fare->>Matrix: Get fare matrix version in effect
    Matrix-->>Fare: Version and fare rules
    Fare-->>MVC: Fare breakdown with matrix version
    MVC-->>Browser: Return result or validation message
    Browser-->>Commuter: Display route, distance, fare, and matrix effective date
```

If geolocation is denied or unavailable, commuters must still be able to choose locations manually. If a route cannot be matched, or no fare matrix version is in effect, the application shows a useful error instead of inventing a distance or fare.

### 2. Submit a fare issue report

```mermaid
sequenceDiagram
    actor Commuter
    participant Browser
    participant MVC as Report Controller
    participant Svc as Report Ticket Service
    participant Repo as Ticket Repository
    participant Mail as Email Sender
    participant Rcpt as Configured Recipient

    Commuter->>Browser: Open report form (from menu or fare result)
    Browser-->>Commuter: Form, pre-filled with trip and fare details if available
    Commuter->>Browser: Select report type, enter details, give consent
    Browser->>MVC: Submit report (POST, anti-forgery token)
    MVC->>MVC: Validate input and check rate limit
    MVC->>Svc: Create report
    Svc->>Svc: Generate unique reference
    Svc->>Repo: Save ticket
    Svc->>Mail: Send to server-configured recipient
    Mail->>Rcpt: Deliver message
    Mail-->>Svc: Accepted or failed
    Svc->>Repo: Record Sent or Failed
    Svc-->>MVC: Reference and status
    MVC-->>Browser: Show reference and Sent / Failed status
```

### 3. Report ticket status and retry

```mermaid
stateDiagram-v2
    [*] --> Saved: Valid report received
    Saved --> Sent: Email service accepted message
    Saved --> Failed: Email send failed
    Failed --> Sent: Retry succeeds
    Failed --> Failed: Retry fails
    Sent --> [*]
```

A failed ticket may be retried. A ticket already marked `Sent` must not be resent through the retry action. `Saved` is the brief state between saving the ticket and the send attempt. Commuters only ever see `Sent` or `Failed`.

### 4. Update the fare matrix

```mermaid
sequenceDiagram
    actor Admin as Administrator
    participant Browser
    participant MVC as Fare Matrix Admin Controller
    participant Svc as Fare Matrix Service
    participant Repo as Fare Matrix Repository

    Admin->>Browser: Open admin area (GET)
    Browser->>MVC: Request fare matrix history
    MVC->>MVC: Require signed-in user with administrator role
    alt Not signed in or not authorized
        MVC-->>Browser: Redirect to sign-in or show access denied
    end
    MVC->>Svc: Get version in effect, history, and open draft
    Svc->>Repo: Load versions
    Repo-->>Svc: Versions
    Svc-->>MVC: History and version in effect
    MVC-->>Browser: Show history and draft form
    Admin->>Browser: Edit rates, effective date, source, change note
    Browser->>MVC: Save draft (POST, anti-forgery token)
    MVC->>Svc: Validate and save draft
    Svc->>Repo: Save draft
    Repo-->>Svc: Draft saved
    Svc-->>MVC: Preview of draft vs version in effect
    MVC-->>Browser: Show preview
    Admin->>Browser: Confirm publish
    Browser->>MVC: Publish (POST, anti-forgery token)
    MVC->>Svc: Publish draft
    Svc->>Repo: Mark version Published (immutable)
    Repo-->>Svc: New version number
    Svc-->>MVC: Version number and effective date
    MVC-->>Browser: Show confirmation
```

From the effective date onward, every new calculation and the public fare matrix view use the new version. Calculations already made keep the version they recorded.

### 5. Fare matrix version lifecycle

```mermaid
stateDiagram-v2
    [*] --> Draft: Create from version in effect, restored version, or seed file
    Draft --> Draft: Edit and save
    Draft --> [*]: Discard draft
    Draft --> Published: Administrator confirms publish
    Published --> Scheduled: Effective date not reached yet
    Published --> InEffect: Effective date reached and latest
    Scheduled --> InEffect: Effective date arrives
    InEffect --> Superseded: A newer version takes effect
    Superseded --> [*]
```

`Draft` and `Published` are the stored statuses. `Scheduled`, `InEffect`, and `Superseded` are derived from effective dates and are shown on the version history screen. A published version is never edited. To change rates, create a new draft.

---

## Cross-cutting concerns

| Concern | Approach |
|---|---|
| **Input validation** | Server-side validation on every POST. Client-side checks are conveniences only. |
| **NCR boundary** | Origin and destination are checked server-side against the NCR boundary, not only restricted in the map UI. |
| **Anti-forgery** | Anti-forgery tokens on all POST forms, including report submission and retry, and every admin save, publish, and restore. |
| **Authentication and authorization** | The Admin area requires a signed-in user who holds the fare matrix administrator role. Enforce this with an authorization policy on the area, not per-button checks in views. Public pages stay anonymous. |
| **Fare matrix integrity** | Published versions are immutable and cannot be deleted. Effective dates must move forward. Rates must be valid before they can be published. |
| **Audit trail** | Each version records who created and published it, when, the source, and the change note. Sign-in attempts and publishes are logged. Never log passwords or report contents. |
| **Concurrency** | One open draft at a time, plus a concurrency check on save and publish so a stale form cannot overwrite newer changes. |
| **Rate limiting** | Report submissions are limited per device/IP. The FSD default is **five submissions per hour**, and the limit must be configurable. Also limit administrator sign-in attempts. |
| **Secrets** | Email credentials, recipient settings, and administrator seed credentials stay outside source control (User Secrets locally, environment variables or a secret manager when deployed). |
| **Report data protection** | Tickets may contain commuter-provided details. Restrict access and avoid logging report contents. |
| **Error handling** | Show user-facing messages for no route match, out-of-NCR points, invalid input, email failure, and no fare matrix in effect. Never fabricate a distance or fare. |
| **HTTPS** | Required for browser geolocation to work outside localhost. Also required to protect administrator sign-in. |
| **Graceful degradation** | Manual map selection is always available if geolocation is denied or unavailable. |

---

## Technology plan

| Area | Planned technology / approach |
|---|---|
| Backend and web framework | C# with ASP.NET Core MVC *(proposed)* |
| UI | Razor Views, HTML, CSS, and JavaScript |
| Architecture | MVC with separated application, domain, and infrastructure layers |
| Map | Browser-based interactive map; provider/library to be finalized |
| Location | Browser Geolocation API with manual map selection as fallback |
| Route data | Team-supplied NCR jeepney route, stop, and distance dataset |
| Ticket and fare matrix storage | Repository abstraction over a database; provider to be finalized. A database is needed because fare matrix versions must be editable at runtime. |
| Administrator access | ASP.NET Core cookie authentication with a role-based authorization policy *(proposed)*; ASP.NET Core Identity is an option for account storage |
| Email | SMTP or transactional email provider; credentials stored outside source control |

The FSD does not specify the final map provider, database, deployment host, email provider, or administrator authentication approach. The team should document these choices before implementation.

---

## Getting started

### Prerequisites

- Git
- .NET SDK compatible with the solution's target framework
- A code editor such as Visual Studio or Visual Studio Code
- The project's NCR jeepney route dataset
- Local configuration for the selected persistence and email providers
- An initial administrator account for fare matrix management (see [Configuration](#configuration))

### Create the solution scaffold

If the repository does not yet contain the projects, a typical setup looks like this (adjust the target framework to your SDK):

```bash
dotnet new sln -n FareLang

dotnet new mvc       -o src/FareLang.Web            -n FareLang.Web
dotnet new classlib  -o src/FareLang.Application    -n FareLang.Application
dotnet new classlib  -o src/FareLang.Domain         -n FareLang.Domain
dotnet new classlib  -o src/FareLang.Infrastructure -n FareLang.Infrastructure
dotnet new xunit     -o tests/FareLang.Tests        -n FareLang.Tests

dotnet sln add src/FareLang.Web src/FareLang.Application src/FareLang.Domain src/FareLang.Infrastructure tests/FareLang.Tests

# Project references follow the dependency rule
dotnet add src/FareLang.Application    reference src/FareLang.Domain
dotnet add src/FareLang.Infrastructure reference src/FareLang.Application src/FareLang.Domain
dotnet add src/FareLang.Web            reference src/FareLang.Application src/FareLang.Infrastructure
dotnet add tests/FareLang.Tests        reference src/FareLang.Application src/FareLang.Domain src/FareLang.Web
```

### Run locally

```bash
# Restore dependencies
dotnet restore

# Build the solution
dotnet build

# Run the MVC web application
dotnet run --project src/FareLang.Web
```

Run automated tests with:

```bash
dotnet test
```

> The application cannot calculate project-specific route fares until the route dataset has been added and an initial fare matrix version exists, either seeded from `fare-matrix.seed.json` or published through the admin screens.

---

## Configuration

Keep credentials and environment-specific settings out of committed source files. Use .NET User Secrets during local development, and environment variables or a secret manager in deployment.

```bash
dotnet user-secrets init --project src/FareLang.Web
dotnet user-secrets set "Email:Host" "<smtp-host>" --project src/FareLang.Web
dotnet user-secrets set "Email:Username" "<username>" --project src/FareLang.Web
dotnet user-secrets set "Email:Password" "<password>" --project src/FareLang.Web
dotnet user-secrets set "Admin:SeedEmail" "<admin-email>" --project src/FareLang.Web
dotnet user-secrets set "Admin:SeedPassword" "<initial-password>" --project src/FareLang.Web
```

### Email settings

| Setting | Purpose |
|---|---|
| `Email:Host` | SMTP host or email provider endpoint |
| `Email:Port` | SMTP port, when applicable |
| `Email:Username` | Email service account username |
| `Email:Password` | Email service credential |
| `Email:FromAddress` | Verified sender address |
| `Email:LtfrbRecipient` | Server-configured report recipient. Use a team test mailbox for the demo unless an official recipient is confirmed. |

### Administrator and fare matrix settings

Final setting names depend on the authentication approach the team chooses.

| Setting | Purpose |
|---|---|
| `Admin:SeedEmail` | Creates the first fare matrix administrator on first run. |
| `Admin:SeedPassword` | Initial password for that account. Change it after first sign-in and never commit it. |
| `FareMatrix:TimeZoneId` | Time zone used to decide whether an effective date has been reached. Use the Philippine time zone. |

### Report rate limit

```json
{
  "ReportRateLimit": {
    "MaxSubmissions": 5,
    "WindowMinutes": 60
  }
}
```

### Initial fare matrix (seed data)

`fare-matrix.seed.json` is read once, on first run with no fare matrix versions, to create **version 1**. After that it is ignored, and all changes go through the admin screens. Rates are deliberately left empty here. Fill them in only after confirming the official values, their source, and their effective date. The seeder should refuse to create version 1 while required values are still `null`.

```json
{
  "FareMatrixSeed": {
    "Source": null,
    "EffectiveDate": null,
    "BaseDistanceKm": 4,
    "DiscountRate": 0.20,
    "Traditional": { "BaseFare": null, "PerSucceedingKm": null },
    "Modern":      { "BaseFare": null, "PerSucceedingKm": null },
    "PartialKilometerTreatment": null,
    "Rounding": null
  }
}
```

The 4 km base distance and 20% discount come from the FSD. Everything marked `null` must be confirmed against the fare matrix adopted by the project.

---

## Fare calculation notes

FareLang's calculation workflow follows the FSD:

1. Apply the selected jeepney type's base fare to the initial **4 km**.
2. Apply the approved succeeding-kilometer rate to the remaining route distance.
3. Apply a **20% discount** to the computed fare when Student, Senior Citizen, or PWD eligibility is selected.

The base fare and succeeding-kilometer rate come from the **fare matrix version in effect** at the time of calculation, and the result records which version was used. The actual peso rates, treatment of partial kilometers, and rounding method must be confirmed using the fare matrix adopted by the project. They are intentionally not hard-coded in this README. Keep verified rates in the fare matrix data rather than scattering constants across controllers and views.

---

## Testing plan

| Area | What to verify |
|---|---|
| Fare calculation | Distance at or under 4 km; distance beyond 4 km; each jeepney type; each discount type; partial-kilometer and rounding behavior once confirmed; the quote records the matrix version used; a clear error when no version is in effect. |
| Route matching | A valid origin/destination pair; no matching route (clear error, no invented distance); points outside NCR. |
| Fare matrix management | Draft, preview, and publish flow; restore creates a new draft; validation rejects empty, zero, negative, and non-numeric rates, a missing source or change note, and an effective date that is not later than the latest published version; published versions cannot be edited or deleted; only one open draft; version in effect is chosen correctly before, on, and after an effective date (including the Philippine time boundary); stale form cannot overwrite newer changes. |
| Admin access | Anonymous users and signed-in users without the administrator role are blocked from every Admin area action; anti-forgery is enforced on save, publish, and restore; the public fare matrix view stays read-only. |
| Report workflow | Valid submission; invalid submission; missing consent; unique references; `Sent` and `Failed` outcomes; retry allowed for `Failed`; retry blocked for `Sent`; rate limit reached. |
| Web layer | Anti-forgery on POST forms; validation messages; pre-filled report form from a fare result. |
| Browser behavior | Geolocation permission denied, manual map selection, HTTPS geolocation, mobile and desktop layouts. |

---

## MVP scope

### Included

- Landing page and navigation to the calculator.
- Interactive map restricted to NCR.
- Browser geolocation and manual origin/destination selection.
- Supplied NCR jeepney route, stop, and distance data.
- Traditional and Modern Jeepney fare calculation.
- Student, Senior Citizen, and PWD 20% discount option.
- Public, read-only fare matrix reference showing the version in effect.
- Fare matrix updates by authorized administrators: sign-in, draft, preview, publish, version history, and restore as a new draft.
- Input validation and user-facing error handling.
- Fare issue report ticket creation and email submission, including Sent/Failed status and failed-email retry.

### Not included in the MVP

- Public transportation routes outside NCR.
- Buses, UV Express, tricycles, taxis, trains, or other non-jeepney modes.
- Live jeepney tracking or arrival-time predictions.
- Digital payments, trip booking, or passenger ticketing.
- A general administrative portal. Only fare matrix updating is admin-facing: no user management screens, report ticket management, or analytics dashboards.
- Automatic import or syncing of fare matrices from LTFRB or other external sources.
- A multi-step approval workflow for fare matrix changes. One administrator publishes, after a confirmation step.
- LTFRB case tracking, acknowledgement, or response integration.

---

## Open decisions and development checklist

### Decisions to document before implementation

- [ ] Map library and tile provider
- [ ] Database provider for ticket and fare matrix storage
- [ ] Email provider (SMTP or transactional)
- [ ] Deployment host
- [ ] Route dataset format and route-matching rules
- [ ] Administrator authentication approach, and who creates and manages administrator accounts
- [ ] Whether publishing a fare matrix needs a second approver
- [ ] Whether the 4 km base distance and 20% discount should ever be editable in the admin screens
- [ ] Currency precision and rounding rules for rates and computed fares

### Checklist

- [ ] Confirm the official fare values, their source, and effective date.
- [ ] Define and validate the NCR route dataset format and route-matching rules.
- [ ] Select the map library and tile provider.
- [ ] Implement MVC pages and calculator request handling.
- [ ] Implement route matching and fare calculation services.
- [ ] Implement fare matrix versioning, draft, preview, publish, and restore.
- [ ] Build the Admin area screens (sign-in, history, edit draft, preview and publish).
- [ ] Add authentication, the administrator role, and the authorization policy for the Admin area.
- [ ] Seed version 1 from the confirmed fare matrix on first run.
- [ ] Show the matrix effective date on fare results and the public fare matrix view.
- [ ] Implement ticket storage, email submission, and retry handling.
- [ ] Add server-side validation and anti-forgery protection to POST forms.
- [ ] Configure rate limiting and protect report data.
- [ ] Test geolocation permission denial and manual map selection.
- [ ] Test mobile and desktop layouts and HTTPS geolocation behavior.

---

## Reusing this document in the FSD

The sections below are written so they can be lifted into the FSD with little editing.

| README section | Suggested use in the FSD |
|---|---|
| System architecture (diagrams and layer table) | Architecture overview and layer responsibilities |
| Project scaffold | Proposed implementation structure or appendix |
| Key components and contracts | Component descriptions and interface list |
| Domain model | Data and entity overview |
| Fare matrix management | Functional requirements, user roles, and business rules for updating the fare matrix |
| Main application flows | Process flows for the calculator, report, and fare matrix update features |
| Cross-cutting concerns | Non-functional and security requirements |
| Open decisions | Assumptions, constraints, and open issues |

Fare matrix updating is an addition to the earlier MVP scope, which listed an administrative portal and fare-matrix management dashboard as out of scope. If the FSD still says that, update its scope and out-of-scope sections so the two documents agree.

The Mermaid diagrams render on GitHub and in most Markdown viewers. To place them in a PDF or Word FSD, paste each diagram into [mermaid.live](https://mermaid.live) and export it as PNG or SVG.

---

## Project team

| Member | Role |
|---|---|
| Adelaine S. Entac | Project team member |
| Andrey Benedict P. Estrope | Project team member |
| Rhea Mae V. Cagil | Project team member |
| Ace Lance T. Benegas | Project team member |

---

**FareLang — Making jeepney fares easier to understand and verify.**