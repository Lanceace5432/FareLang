# FareLang
An application that helps Filipino commuters check the correct fare based on official LTFRB or LGU fare matrices.

**Public Transportation Fare Verification System — NCR Edition**

FareLang is an academic web application concept that helps commuters in the **National Capital Region (NCR), Philippines** check jeepney fares. The prototype estimates regular and discounted fares using the project's versioned fare matrix. Version 1 follows the [September 28, 2026 LTFRB fare guides](#be-02-fare-guides-and-verification).

> **Project status:** Academic MVP / in development
> **Scope:** Traditional PUJs and Aircon Modern and Electric PUJs within NCR. FareLang currently uses **Modern** for the latter category.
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
  - [Connect to the existing FareLang database](#connect-to-supabase)
  - [Inspect the transit tables](#inspect-the-transit-tables)
- [Configuration](#configuration)
- [Fare calculation notes](#fare-calculation-notes)
- [Testing plan](#testing-plan)
- [MVP scope](#mvp-scope)
- [Open decisions and development checklist](#open-decisions-and-development-checklist)
- [Reusing this document in the FSD](#reusing-this-document-in-the-fsd)
- [Project team](#project-team)

---

## What FareLang does

The list below describes the MVP scope. Today, the form at `/FareQuote` accepts a jeepney type, passenger type, and distance in kilometers. It shows the regular fare, discount percentage and amount, final fare, and applicable matrix version and effective date. Connecting the map to the existing Supabase transit tables is a planned step.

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
        STORE[(Supabase PostgreSQL)]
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
    ROUTEDATA --> STORE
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
│   │       ├── PassengerType.cs             # Regular, Student, SeniorCitizen, Pwd
│   │       ├── FareMatrixStatus.cs          # Draft, Published
│   │       ├── ReportType.cs                # Overcharging, RefusedDiscount, MissingFareMatrix, Other
│   │       └── EmailStatus.cs               # Sent, Failed
│   │
│   └── FareLang.Infrastructure/
│       ├── RouteData/PostgresRouteDataProvider.cs    # Planned reader for existing public transit tables
│       ├── Identity/                                 # Administrator accounts, if ASP.NET Core Identity is chosen
│       ├── Persistence/
│       │   ├── FareLangDbContext.cs                  # EF Core context for Supabase PostgreSQL
│       │   ├── FareMatrixRepository.cs
│       │   ├── FareMatrixSeeder.cs                   # Creates the first matrix when the versions table is empty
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
| `PostgresRouteDataProvider` (planned) | Infrastructure | Reads routes, trips, stops and stop order to find a ride between two stops. | Existing Supabase transit tables in `public` |
| `FareMatrixRepository` | Infrastructure | Stores fare matrix versions, returns the version in effect, and ensures a published version is never changed. | Supabase PostgreSQL via EF Core |
| `FareMatrixSeeder` | Infrastructure | Creates version 1 when no versions exist yet. | `FareLangDbContext` |
| `TicketRepository` | Infrastructure | Persists report tickets and their email status. | Supabase PostgreSQL via EF Core |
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
        +decimal BaseFare
        +decimal RatePerKm
    }
    class FareQuote {
        +int FareMatrixVersion
        +DateOnly FareMatrixEffectiveDate
        +JeepneyType JeepneyType
        +PassengerType PassengerType
        +decimal DistanceKm
        +decimal RegularFare
        +decimal DiscountPercentage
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
    class PassengerType {
        <<enumeration>>
        Regular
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
    FareQuote --> JeepneyType
    FareQuote ..> FareMatrixVersion : priced with
    FareQuote --> PassengerType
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
| Rounding and partial-kilometer treatment | The calculator currently applies the [project's calculation choices](#be-02-fare-guides-and-verification) across versions. |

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

### 1. Calculate a jeepney fare from map selections (planned)

```mermaid
sequenceDiagram
    actor Commuter
    participant Browser
    participant MVC as Calculator Controller
    participant Route as Route Service
    participant Data as Supabase public transit tables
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

BE-11 displays `Saved` after the database write succeeds. The email and retry steps in these diagrams are planned for BE-12. Only a failed delivery will be eligible for retry.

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
    [*] --> Draft: Create from version in effect, restored version, or initial fare rules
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
| Route data | Existing Supabase tables in `public`. The route reader and distance mapping are planned. |
| Ticket and fare matrix storage | Supabase PostgreSQL through EF Core and Npgsql in the private `farelang` schema. |
| Administrator access | ASP.NET Core cookie authentication, a server-side session and the `AdminOnly` MVC policy |
| Email | SMTP or transactional email provider; credentials stored outside source control |

The FSD does not specify the final map provider, deployment host, email provider, or administrator authentication approach. The team should document these choices before implementation.

---

## Getting started

### Connect to Supabase

Open the existing **FareLang** project in Supabase. In **Table Editor**, select the `public` schema and confirm that it contains `routes`, `trips`, `stop_times` and `stops`. The team already has these tables. FareLang uses a second schema named `farelang` in the same database for versioned prices.

Install the .NET 10 SDK and run the commands below in PowerShell from the repository root. Check the selected Supabase branch before starting the app. The dashboard labels `main` as **Production**, and app startup applies pending fare migrations to whichever database you configure.

1. Open **Connect** in the Supabase project. Choose the direct connection on a network with IPv6, or the **Session pooler** on IPv4. Copy the host, port, database and username from the same option. The session pooler username includes the project reference. [Supabase connection guide](https://supabase.com/docs/guides/database/connecting-to-postgres)
2. In **Database Settings → SSL Configuration**, download the database root certificate. Save the connection in .NET User Secrets on each developer’s machine. Use the database password, the full username from **Connect**, and the absolute path to the certificate. The app reads this setting on the server.

   ```powershell
   dotnet user-secrets set "ConnectionStrings:FareLangDb" 'Host=<host>;Port=5432;Database=postgres;Username=<username>;Password="<database-password>";SSL Mode=VerifyFull;Root Certificate=<absolute-path-to-ca.crt>' --project FareLang/FareLang
   ```

3. Restore the solution, run its tests and start the MVC server.

   ```powershell
   dotnet restore FareLang/FareLang.slnx
   dotnet test FareLang/FareLang.slnx
   dotnet run --project FareLang/FareLang --launch-profile http
   ```

4. Open the [local fare quote form](http://localhost:5020/FareQuote). Startup creates the fare tables under `farelang` and seeds version 1 when the versions table is empty. In Table Editor, switch the schema selector from `public` to `farelang` to see the fare tables. In **SQL Editor**, run the following query to verify the prices. A newly seeded matrix has two rules.

   ```sql
   SELECT v."VersionNumber", v."EffectiveDate", r."JeepneyType", r."BaseFare", r."RatePerKm"
   FROM farelang."FareMatrixVersions" AS v
   JOIN farelang."FareRules" AS r ON r."FareMatrixVersionEntityId" = v."Id"
   ORDER BY v."VersionNumber", r."JeepneyType";
   ```

### Inspect the transit tables

**BE-01 verification (commit `61217d5`).** A read-only check of the configured Supabase database found migration `20261213025100_InitialPostgresFareMatrix`, both fare tables, their primary keys and both expected unique-index names. The stored version 1 rates matched the local SQLite matrix, including both jeepney types. All four public transit tables were present.

On a fresh, disposable PostgreSQL database, two consecutive app startups each left one migration record, one matrix and two rules. Submitting the Modern 6 km form after each startup returned **₱21.75** from version 1. All four public test tables retained their sample rows. The solution test run passed **24 of 24** tests. The hosted check establishes the current schema and fare data. Historical transit row counts would require a pre-migration baseline.

Run this read-only query in the same project's **SQL Editor** before implementing route matching. The Table Editor shows the four table names. The query gives the actual column names and types the route reader will need.

```sql
SELECT table_name, column_name, data_type
FROM information_schema.columns
WHERE table_schema = 'public'
  AND table_name IN ('routes', 'trips', 'stop_times', 'stops')
ORDER BY table_name, ordinal_position;
```

| Existing table | What to verify for route matching |
|---|---|
| `public.routes` | Route identifier and display name for the jeepney service. |
| `public.trips` | Trip identifier and its link to a route. Trips on one route can follow different directions. |
| `public.stop_times` | Links from a trip to its stops, their order, and any cumulative distance along the trip. Confirm distance units from the dataset. |
| `public.stops` | Stop identifier, name, and coordinates for matching a map selection to a boarding or alighting stop. |

### Delivering the project with Supabase

- **Fare quotes (implemented).** The MVC server reads versioned fares through EF Core and Npgsql. Keep the database credentials on the server and leave the `farelang` schema outside the Supabase Data API’s exposed schemas.
- **Fare matrix drafts (BE-09).** The `FareMatrixDrafts` migration adds creator, timestamp and revision fields. A filtered unique index allows one open draft. If the database already contains multiple drafts, reconcile them before migration. Publishing and restoring versions are planned for BE-10.
- **Reporting.** Startup applies the `AddReportTickets` migration. FareLang saves reports and issues references. Email delivery and retries are planned for BE-12.
- **Deployment.** Use a separate Supabase project for production. Set `ConnectionStrings__FareLangDb` in the web host’s secrets and make the CA certificate available at its configured path. The startup role needs permission to create the schema and manage its tables. Test each migration in development before deployment.
- **Existing SQLite data.** The PostgreSQL migration starts a fresh schema. If a local database contains custom matrices, back it up, import the versions and their associated rules, and reconcile version numbers, row counts and a known quote before switching users over.
- **Verification.** Repository tests use isolated in-memory SQLite databases. For database changes, also start the app twice against development PostgreSQL and confirm that the query above returns one copy of each seeded rule.

---

## Configuration

Local development reads the database connection and administrator credentials from .NET User Secrets. Email and report limits are planned features.

### Email settings

| Setting | Purpose |
|---|---|
| `Email:Host` | SMTP host or email provider endpoint |
| `Email:Port` | SMTP port, when applicable |
| `Email:Username` | Email service account username |
| `Email:Password` | Email service credential |
| `Email:FromAddress` | Verified sender address |
| `Email:LtfrbRecipient` | Server-configured report recipient. Use a team test mailbox for the demo unless an official recipient is confirmed. |

### Provision an administrator

The project owner approves one administrator per deployment. With either setting missing, administrator sign-in is disabled. From the repository root, run the following in PowerShell 7. Enter a password of 15–256 characters at the masked prompt. The helper uses the ASP.NET Core Identity password hasher and exits before database startup.

```powershell
dotnet build FareLang/FareLang
$adminEmail = Read-Host 'Approved administrator email'
$adminPassword = Read-Host 'Administrator password' -AsSecureString
$adminHash = [System.Net.NetworkCredential]::new('', $adminPassword).Password |
    dotnet FareLang/FareLang/bin/Debug/net10.0/FareLang.dll --hash-admin-password
Remove-Variable adminPassword
if ($LASTEXITCODE -ne 0 -or !$adminHash) { throw 'Could not generate the password hash.' }
@{ 'Admin:Email' = $adminEmail; 'Admin:PasswordHash' = $adminHash } |
    ConvertTo-Json -Compress | dotnet user-secrets set --project FareLang/FareLang
Remove-Variable adminHash
dotnet run --project FareLang/FareLang --launch-profile https
```

Open [Administrator Login](https://localhost:7044/Admin/Account/Login). A successful sign-in opens `/Admin`. Both login URLs share a limit of five attempts per minute per client IP. Signing out revokes the session immediately. Sessions expire after 30 minutes and live in the server process, so restarting the app signs everyone out.

For deployment, configure `Admin__Email` and `Admin__PasswordHash` in the host's secrets. Restart the server after changing or removing credentials to invalidate existing sessions. This configuration assumes one application instance.

MVC controllers require the Administrator role by default. Mark public actions with `[AllowAnonymous]` and keep management actions in protected controllers. The global anti-forgery filter checks state-changing MVC requests.

### Fare reports and rate limits

The calculator's **Report a Problem** link opens the LTFRB complaints page. To save a ticket in FareLang, choose **Report a problem with this fare** after calculating a quote at `/FareQuote`. This copies the jeepney type, passenger type, distance, fares and matrix version into an editable trip description. Treat this as commuter-provided context. Map-based trip details depend on BE-06.

At `/Report/Create`, choose a concern, describe what happened and give consent. A successful submission stores a row in `farelang."ReportTickets"` and opens a receipt. Keep its reference to check status on the same form. The lookup shows only the reference and status. The report contents stay private.

The server limits submission attempts per client IP per application instance. Invalid POST attempts count toward the limit. Reading the form and checking status are unrestricted by this policy. Configure the window in `appsettings.json`.

```json
{
  "ReportRateLimit": {
    "MaxSubmissions": 5,
    "WindowMinutes": 60
  }
}
```

### Initial fare matrix

`FareLang/FareLang/Data/FareMatrixSeeder.cs` creates version 1 when the versions table is empty. Its Traditional and Modern rules take effect on September 28, 2026. See the [BE-02 guide comparison](#be-02-fare-guides-and-verification) for the rates and scope of the check.

---

## Fare calculation notes

### How the current quote is calculated

1. On `/FareQuote`, select Traditional or Modern, choose a passenger type, and enter a distance from **1 to 50 km** inclusive. All three fields are required. Fractional kilometers are supported.
2. The server uses today's Philippine date to select the latest published row in `farelang."FareMatrixVersions"` whose effective date has arrived. If two versions share that date, the higher version number wins. It reads the selected jeepney type's base fare and rate per km from the matching row in `farelang."FareRules"`.
3. The first **4 km** cost the base fare. The service computes `base fare + max(0, distance in km − 4) × rate per km`. It uses the same rule for both the regular fare and the [passenger fare](#be-03-passenger-discounts-and-fare-breakdown), rounding each to the nearest **₱0.25**.

With version 1 in effect, a 6 km Modern ride costs ₱17.00 for the first 4 km plus 2 × ₱2.40. The subtotal is ₱21.80, so the displayed regular fare is **₱21.75**.

### BE-02 fare guides and verification

Version 1 uses the following LTFRB guides effective **September 28, 2026**. The project's `JeepneyType.Modern` currently represents **Aircon Modern and Electric PUJs**. Non-aircon Modern PUJs are outside this category.

| FareLang category | LTFRB fare guide | First 4 km | Each succeeding km |
|---|---|---:|---:|
| Traditional | [Traditional PUJ](https://drive.google.com/file/d/15IcGdAKFdlSAqaCy8SHh759e6OP8mIZF/view) | ₱14.00 | ₱2.00 |
| Modern | [Aircon Modern and Electric PUJ](https://drive.google.com/file/d/1xBNN-_KPeCwPeeYd4cAx1UtB2wMbA9NO/view) | ₱17.00 | ₱2.40 |

An independent check found that the project formula matched **all 200 published amounts**. It covered 50 whole-kilometer distances (1–50 km) × 2 vehicle categories × 2 fares (regular and 20% discounted). This comparison is separate from the automated test suite.

The whole-kilometer tables leave two cases open. FareLang makes the following implementation choices.

- **Fractional kilometers.** FareLang charges the exact fraction beyond 4 km. At 4.5 km, the charge above the base is half the succeeding-kilometer rate.
- **Exact midpoints.** FareLang uses decimal arithmetic and `MidpointRounding.AwayFromZero` for ties between quarter-peso amounts. For example, ₱14.125 rounds to ₱14.25.

**Historical references only.** The `origin/F-11` view links to the October 8, 2023 [Traditional PUJ](https://ltfrb.gov.ph/wp-content/uploads/2024/11/Fare-Guide_Traditional-PUJ-Provisional-Fare-Increase_08Oct2023.pdf) and [non-aircon Modern PUJ](https://ltfrb.gov.ph/wp-content/uploads/2024/11/Fare-Guide_Modernized-Non-Aircon-Provisional-Fare-Increase_08Oct2023.pdf) guides. They describe earlier rates and do not supply the v1 values.

### BE-09 fare previews

Sign in at `/Admin` and select **Manage fare matrix draft** to open `/Admin/FareMatrix`. The editor opens the saved draft or starts with the rates in effect today in the Philippines. Enter positive rates for both jeepney types, a source and a change note. Choose an effective date later than every published version, including scheduled versions. The editor currently accepts up to two decimal places per rate.

**Preview fares** compares regular and discounted fares at 4, 7 and 10 km without saving. **Save draft** records the signed-in creator and UTC timestamps. Editing keeps the original creator and creation time. **Discard draft** asks for confirmation. Public quotes continue to use the published version in effect throughout.

Each save changes the draft revision. A stale preview, save or discard returns HTTP 409. Reload the latest draft before retrying. All three actions require an administrator session and an anti-forgery token.

The preview calls `FareCalculationService.CalculateFare` with the proposed rule for each jeepney type. The static method shares the quote formula and needs no repository, clock, or published matrix.

```csharp
using FareLang.Services;

var proposal = new FareRule(BaseFare: 20m, RatePerKm: 3m);
decimal preview = FareCalculationService.CalculateFare(proposal, 6.5m); // ₱27.50
```

For previews, supply a non-null rule and a distance from 1 through 50 km. Both rates must be positive, even within the first 4 km. The method rejects missing rules with `ArgumentNullException`, invalid distances or discount fractions with `ArgumentOutOfRangeException`, and invalid rates with `InvalidFareRuleException`.

For regular quotes, a missing or invalid rule in a published matrix raises `InvalidFareRuleException`. If no published matrix is in effect, the service raises `FareMatrixUnavailableException`. Both derive from `InvalidOperationException`.

### BE-03 passenger discounts and fare breakdown

The server assigns **0%** to Regular and **20%** to Student, Senior Citizen, and PWD. The form accepts one passenger type. The server ignores submitted fares and discount rates. Existing service calls that omit the passenger type continue to return Regular quotes.

The service applies the discount to the **unrounded subtotal** and rounds the final fare once to the nearest ₱0.25 with `MidpointRounding.AwayFromZero`. The displayed discount amount equals the rounded regular fare minus the rounded final fare.

For a 7 km Modern trip under v1, the subtotal is ₱24.20. A Student pays ₱24.20 × 0.80 = ₱19.36 before rounding. The breakdown shows **₱24.25 regular fare**, **₱5.00 discount (20%)**, and **₱19.25 final fare**.

### How map selections will produce the distance

The planned route reader will match each selected location to a stop in `public.stops`, then find a trip in `public.stop_times` that serves both stops with boarding before alighting. It will use `public.trips` to identify the route in `public.routes`. Validate those joins against the actual identifiers from the schema inspection above.

If the dataset supplies cumulative distances, subtract the boarding value from the alighting value **on the same trip** and convert the result to kilometers. For example, cumulative readings of 2 km and 8 km give a 6 km ride. If the trip has no usable distance, the team needs verified along-route segment lengths before quoting that journey. Stop order and timestamps alone cannot establish kilometers. Once the distance is available, pass it and the selected jeepney type to the existing fare service.

---

## Testing plan

| Area | What to verify |
|---|---|
| Fare calculation | Check both jeepney types at and beyond 4 km, the 1–50 km limits, fractional distances, midpoint rounding, and discounts before rounding. Verify the quote records its matrix version and distinguishes an unavailable matrix from an invalid rule. |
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
- [x] Select Supabase PostgreSQL for fare matrices and future tickets
- [ ] Email provider (SMTP or transactional)
- [ ] Deployment host
- [ ] Route dataset format and route-matching rules
- [x] Project owner provisions an approved administrator through server secrets.
- [ ] Whether publishing a fare matrix needs a second approver
- [ ] Whether the 4 km base distance and 20% discount should ever be editable in the admin screens
- [ ] Currency precision for administrator-entered rates
- [x] Document fractional distances and quarter-peso rounding for computed fares.

### Checklist

- [x] Check the v1 regular and discounted fares against both September 28, 2026 LTFRB guides.
- [ ] Verify the transit table keys, stop order, distance coverage and units against a known trip in Supabase.
- [ ] Select the map library and tile provider.
- [ ] Implement MVC pages and calculator request handling.
- [ ] Connect the route reader to the map and pass matched trip distances to the existing fare calculation service.
- [x] Let administrators create, edit, preview and discard one fare matrix draft.
- [ ] Add fare matrix history, confirmed publication and restore as a new draft.
- [x] Add authentication, the administrator role, and the authorization policy for the Admin area.
- [ ] Seed version 1 from the confirmed fare matrix on first run.
- [ ] Show the matrix effective date on fare results and the public fare matrix view.
- [x] Store fare reports and issue unique ticket references.
- [ ] Implement email submission and retry handling.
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
