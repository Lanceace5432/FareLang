# FareLang
An application that helps Filipino commuters check the correct fare based on official LTFRB or LGU fare matrices.

**Public Transportation Fare Verification System — NCR Edition**

FareLang is an academic web application concept that helps commuters in the **National Capital Region (NCR), Philippines** verify jeepney fares. A commuter selects an origin and destination, chooses a jeepney type, and indicates any eligible passenger discount to see an estimated fare based on the project's verified LTFRB fare rules and the supplied NCR jeepney route data.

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
- **Fare verification** — fares are calculated for Traditional and Modern Jeepneys using the fare rules adopted by the project.
- **Passenger discount** — a 20% discount is applied when Student, Senior Citizen, or PWD eligibility is selected.
- **Fare matrix reference** — a view of the jeepney fare matrix used as the calculation reference.
- **Fare issue reporting** — a report ticket is created for suspected overcharging, refused discounts, missing fare matrices, or other fare concerns, then emailed to a server-configured recipient.
- **Submission feedback** — each valid report receives a unique reference and shows its actual email status (`Sent` or `Failed`).

---

## System architecture

FareLang follows the **Model–View–Controller (MVC)** pattern, with application, domain, and infrastructure responsibilities kept in separate projects. ASP.NET Core MVC is the proposed implementation baseline. The FSD requires an MVC request model but does not prescribe a framework.

### Context and component view

```mermaid
flowchart TD
    COM[Commuter]
    subgraph CLIENT[Browser]
        VIEW[Razor Views and UI]
        MAP[Map UI and JavaScript]
        GEO[Browser Geolocation]
    end
    subgraph WEB[Web Layer - FareLang.Web]
        CTRL[MVC Controllers]
        VALID[Validation, Anti-forgery, Rate limiting]
    end
    subgraph APP[Application Layer - FareLang.Application]
        ROUTE[Route Matching Service]
        FARE[Fare Calculation Service]
        REPORT[Report Ticket Service]
    end
    subgraph DOMAIN[Domain Layer - FareLang.Domain]
        MODEL[Routes, Stops, Fare Rules, Fare Quotes, Report Tickets]
    end
    subgraph INFRA[Infrastructure Layer - FareLang.Infrastructure]
        ROUTEDATA[NCR Route Data Provider]
        RULEDATA[Fare Rule Provider]
        STORE[(Ticket Repository / Database)]
        EMAIL[Email Sender]
    end
    RECIPIENT[Configured Email Recipient]
    MAPSERVICE[Map Tile Provider]

    COM --> VIEW
    VIEW <--> MAP
    MAP --> GEO
    MAP <--> MAPSERVICE
    VIEW -->|HTTP GET / POST| CTRL
    CTRL --> VALID
    CTRL --> ROUTE
    CTRL --> FARE
    CTRL --> REPORT
    ROUTE --> ROUTEDATA
    ROUTE --> MODEL
    FARE --> RULEDATA
    FARE --> MODEL
    REPORT --> STORE
    REPORT --> EMAIL
    EMAIL --> RECIPIENT
```

### Layer responsibilities

| Layer | Project | Responsibility |
|---|---|---|
| **Presentation** | `FareLang.Web` (Views, `wwwroot`) | Displays the landing page, calculator, map, fare result, fare matrix, and report form. Handles map interaction and optional browser geolocation. |
| **Web / MVC** | `FareLang.Web` (Controllers, Models) | Handles HTTP requests, binds and validates form data, applies anti-forgery and rate-limit protection, and returns views or results. |
| **Application** | `FareLang.Application` | Coordinates route matching, fare calculation, report creation, email submission, and the retry workflow. Defines interfaces for everything infrastructure provides. |
| **Domain** | `FareLang.Domain` | Holds core concepts and rules: jeepney types, fare rules, fare quotes, report tickets, and their status rules. Depends on nothing else. |
| **Infrastructure** | `FareLang.Infrastructure` | Implements the application interfaces: route dataset access, fare rule loading, ticket persistence, and email delivery. Replaceable without touching business logic. |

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
│   │   │   ├── FareMatrixController.cs      # Fare matrix reference view
│   │   │   └── ReportController.cs          # Create, submit, retry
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
│   │   └── Program.cs                       # DI registration, middleware, rate limiter
│   │
│   ├── FareLang.Application/
│   │   ├── Interfaces/
│   │   │   ├── IRouteMatchingService.cs
│   │   │   ├── IFareCalculationService.cs
│   │   │   ├── IReportTicketService.cs
│   │   │   ├── IRouteDataProvider.cs
│   │   │   ├── IFareRuleProvider.cs
│   │   │   ├── ITicketRepository.cs
│   │   │   └── IEmailSender.cs
│   │   ├── DTOs/
│   │   │   ├── RouteMatchResult.cs
│   │   │   ├── FareBreakdown.cs
│   │   │   ├── ReportSubmission.cs
│   │   │   └── ReportSubmissionResult.cs
│   │   └── Services/
│   │       ├── RouteMatchingService.cs
│   │       ├── FareCalculationService.cs
│   │       └── ReportTicketService.cs
│   │
│   ├── FareLang.Domain/
│   │   ├── Entities/
│   │   │   ├── JeepneyRoute.cs
│   │   │   ├── RouteStop.cs
│   │   │   └── ReportTicket.cs
│   │   ├── Models/
│   │   │   ├── FareRule.cs
│   │   │   ├── FareQuote.cs
│   │   │   └── GeoPoint.cs
│   │   └── Enums/
│   │       ├── JeepneyType.cs               # Traditional, Modern
│   │       ├── DiscountType.cs              # None, Student, SeniorCitizen, Pwd
│   │       ├── ReportType.cs                # Overcharging, RefusedDiscount, MissingFareMatrix, Other
│   │       └── EmailStatus.cs               # Sent, Failed
│   │
│   └── FareLang.Infrastructure/
│       ├── Data/
│       │   ├── Routes/ncr-jeepney-routes.json    # Team-supplied route, stop, distance data
│       │   └── FareRules/fare-rules.json         # Verified rates, effective date, source
│       ├── RouteData/JsonRouteDataProvider.cs
│       ├── FareRules/JsonFareRuleProvider.cs
│       ├── Persistence/
│       │   ├── FareLangDbContext.cs              # If a relational provider is chosen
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
        │   ├── RouteMatchingServiceTests.cs
        │   └── ReportTicketServiceTests.cs
        └── Web/CalculatorControllerTests.cs
```

**Project responsibilities**

- `FareLang.Web` — MVC controllers, Razor Views, view models, static assets, and application startup.
- `FareLang.Application` — use-case services, DTOs, and interfaces for infrastructure operations.
- `FareLang.Domain` — core entities, value models, enums, and fare/report rules.
- `FareLang.Infrastructure` — route dataset access, fare rule loading, ticket persistence, and email implementation.
- `FareLang.Tests` — automated tests for route matching, fare calculation, and report workflows.

---

## Key components and contracts

| Component | Layer | Purpose | Depends on |
|---|---|---|---|
| `CalculatorController` | Web | Accepts origin, destination, jeepney type, and discount; validates NCR boundaries; returns a result or a useful error. | `IRouteMatchingService`, `IFareCalculationService` |
| `ReportController` | Web | Shows the report form (pre-filled from a fare result when available), submits reports, handles retry. | `IReportTicketService` |
| `RouteMatchingService` | Application | Matches the selected points to a supplied route and returns the route distance. Returns "no match" rather than inventing a distance. | `IRouteDataProvider` |
| `FareCalculationService` | Application | Applies the base fare to the first 4 km, the succeeding-kilometer rate to the rest, then the 20% discount when eligible. | `IFareRuleProvider` |
| `ReportTicketService` | Application | Validates a report, generates a unique reference, saves the ticket, attempts the email, records `Sent` or `Failed`, and runs retries. | `ITicketRepository`, `IEmailSender` |
| `JsonRouteDataProvider` | Infrastructure | Reads the supplied NCR route, stop, and distance dataset. | Data files |
| `JsonFareRuleProvider` | Infrastructure | Loads verified fare rules from configuration or data, so rates never live in controllers or views. | Data files |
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
    class FareRule {
        +JeepneyType Type
        +decimal BaseDistanceKm
        +decimal BaseFare
        +decimal PerSucceedingKm
        +decimal DiscountRate
    }
    class FareQuote {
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
    class EmailStatus {
        <<enumeration>>
        Sent
        Failed
    }
    JeepneyRoute "1" o-- "many" RouteStop
    FareRule --> JeepneyType
    FareQuote --> DiscountType
    ReportTicket --> EmailStatus
```

The class and property names above are a starting point. Align them with the entities and data fields named in the FSD when implementing.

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
    MVC->>Fare: Calculate fare using configured rule
    Fare-->>MVC: Fare breakdown
    MVC-->>Browser: Return result or validation message
    Browser-->>Commuter: Display route, distance, and fare
```

If geolocation is denied or unavailable, commuters must still be able to choose locations manually. If a route cannot be matched, the application shows a useful error instead of inventing a distance.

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

---

## Cross-cutting concerns

| Concern | Approach |
|---|---|
| **Input validation** | Server-side validation on every POST. Client-side checks are conveniences only. |
| **NCR boundary** | Origin and destination are checked server-side against the NCR boundary, not only restricted in the map UI. |
| **Anti-forgery** | Anti-forgery tokens on all POST forms, including report submission and retry. |
| **Rate limiting** | Report submissions are limited per device/IP. The FSD default is **five submissions per hour**, and the limit must be configurable. |
| **Secrets** | Email credentials and recipient settings stay outside source control (User Secrets locally, environment variables or a secret manager when deployed). |
| **Report data protection** | Tickets may contain commuter-provided details. Restrict access and avoid logging report contents. |
| **Error handling** | Show user-facing messages for no route match, out-of-NCR points, invalid input, and email failure. Never fabricate a distance or fare. |
| **HTTPS** | Required for browser geolocation to work outside localhost. |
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
| Ticket storage | Repository abstraction; database provider to be finalized |
| Email | SMTP or transactional email provider; credentials stored outside source control |

The FSD does not specify the final map provider, database, deployment host, or email provider. The team should document these choices before implementation.

---

## Getting started

### Prerequisites

- Git
- .NET SDK compatible with the solution's target framework
- A code editor such as Visual Studio or Visual Studio Code
- The project's NCR jeepney route dataset
- Local configuration for the selected persistence and email providers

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

> The application cannot calculate project-specific route fares until the route dataset and verified fare rules have been added and configured.

---

## Configuration

Keep credentials and environment-specific settings out of committed source files. Use .NET User Secrets during local development, and environment variables or a secret manager in deployment.

```bash
dotnet user-secrets init --project src/FareLang.Web
dotnet user-secrets set "Email:Host" "<smtp-host>" --project src/FareLang.Web
dotnet user-secrets set "Email:Username" "<username>" --project src/FareLang.Web
dotnet user-secrets set "Email:Password" "<password>" --project src/FareLang.Web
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

### Report rate limit

```json
{
  "ReportRateLimit": {
    "MaxSubmissions": 5,
    "WindowMinutes": 60
  }
}
```

### Fare rules

Rates are deliberately left empty here. Fill them in only after confirming the official values, their source, and their effective date.

```json
{
  "FareRules": {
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

The actual peso rates, treatment of partial kilometers, and rounding method must be confirmed using the fare matrix adopted by the project. They are intentionally not hard-coded in this README. Keep verified rates in configuration or fare-rule data rather than scattering constants across controllers and views.

---

## Testing plan

| Area | What to verify |
|---|---|
| Fare calculation | Distance at or under 4 km; distance beyond 4 km; each jeepney type; each discount type; partial-kilometer and rounding behavior once confirmed. |
| Route matching | A valid origin/destination pair; no matching route (clear error, no invented distance); points outside NCR. |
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
- LTFRB fare matrix reference.
- Input validation and user-facing error handling.
- Fare issue report ticket creation and email submission, including Sent/Failed status and failed-email retry.

### Not included in the MVP

- Public transportation routes outside NCR.
- Buses, UV Express, tricycles, taxis, trains, or other non-jeepney modes.
- Live jeepney tracking or arrival-time predictions.
- Digital payments, trip booking, or passenger ticketing.
- Administrative portal or fare-matrix management dashboard.
- LTFRB case tracking, acknowledgement, or response integration.

---

## Open decisions and development checklist

### Decisions to document before implementation

- [ ] Map library and tile provider
- [ ] Database provider for ticket storage
- [ ] Email provider (SMTP or transactional)
- [ ] Deployment host
- [ ] Route dataset format and route-matching rules

### Checklist

- [ ] Confirm the official fare values, their source, and effective date.
- [ ] Define and validate the NCR route dataset format and route-matching rules.
- [ ] Select the map library and tile provider.
- [ ] Implement MVC pages and calculator request handling.
- [ ] Implement route matching and fare calculation services.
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
| Main application flows | Process flows for the calculator and report features |
| Cross-cutting concerns | Non-functional and security requirements |
| Open decisions | Assumptions, constraints, and open issues |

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