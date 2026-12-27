<div align="center">

<img src="src/Nullref.HireHub.Website/public/brand/hirehub-mark.svg" width="80" alt="HireHub logo">

# HireHub

**Fill shifts faster. Stay compliant.**

A multi-tenant applicant tracking system for medical staffing agencies and healthcare recruiters:<br>
web app, mobile app, public careers site and integration API.

Designed and built by **Chris Davis**.

![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Angular](https://img.shields.io/badge/Angular-22-DD0031?logo=angular&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![Flutter](https://img.shields.io/badge/Flutter-mobile-02569B?logo=flutter&logoColor=white)

### [▶ Watch the video](https://hirehub.cc/demo/demo.mp4) &nbsp;·&nbsp; [Try the live demo](https://hirehub.cc/demo) &nbsp;·&nbsp; [Website](https://hirehub.cc)

<a href="https://hirehub.cc/demo/demo.mp4"><img src="documentation/screenshots/video-thumbnail.jpg" width="820" alt="Watch the 3-minute narrated walkthrough"></a>

<sub>Narrated walkthrough, 3 min 25 s. Ctrl+click (Cmd+click on Mac) to open it in a new tab.</sub>

</div>

---

## The problem

Medical staffing is won on speed and lost on paperwork. A nurse who is ready today can be placed today, but only if someone knows their license, certifications and documents are in order. HireHub puts the hiring pipeline and the credential record in one place, so a recruiter sees who is ready to submit, what is missing, and what is about to expire.

**The demo needs no sign-up and no password:** open [hirehub.cc/demo](https://hirehub.cc/demo) and pick a persona.

## What it does

### Recruit
- **My Desk**: each recruiter's day, with weekly submittals, interviews, offers and starts, plus a to-do list.
- **Kanban board and list view** with per-job pipelines, stage rules, saved views, filters and custom fields.
- **Work queues** for candidates not contacted, clients owing an answer, overdue feedback and expiring credentials.
- **Hotlists, talent pool and referrals**, CSV import and duplicate detection.
- **Interviews**: panels, interview kits, structured scorecards and candidate self-scheduling.
- **Offers** with approval steps, separation of duties and typed-name acceptance.

### Place
- **Clients and facilities**, submittals and follow-ups.
- **Assignment timeline** showing who is working where, until when, and which credentials run out on the way.
- **Ending-soon queue** that suggests next jobs by rule and shows its reasons.

### Stay compliant
- **Credential readiness** on every board card, an expiry radar, renewal reminders and a licensed-in map.
- **Audit log that records who viewed a record**, not only who changed it.
- **Permanent stage history**, retention policies, legal holds and a purge worker.
- **Self-identification data kept apart** from the data used to make hiring decisions.

### Engage candidates
- **Branded careers site** with an embeddable widget, XML job feed and printable QR job flyers.
- **Resume-first apply** that fills in details by parsing the resume, with drop-off shown for each question.
- **Candidate status portal**, two-way messaging and a worklist of anyone waiting too long.

### Run the business
- **Analytics**: funnel, source yield, team, demand, time to fill, and a TV wallboard.
- **Owner view**: gross profit booked ahead and which clients and job boards pay off.
- **Automations, SLA alerts and Slack or Microsoft Teams notifications.**
- **Self-service setup**: a first-run wizard creates roles, pipelines and policies without a developer.

### Connect
- **Integration API** for job boards and other systems, with API tokens and a generated .NET client package.

## Screenshots

All screenshots use made-up demo data.

### Start the day on My Desk
This week's submittals, interviews, offers and starts, plus what needs doing.

![My Desk](documentation/screenshots/my-desk.png)

### Work the queues
Candidates not contacted, clients owing an answer, overdue feedback and expiring credentials.

![Work queues](documentation/screenshots/queues.png)

### Never miss an expiry
See licenses and certifications before they lapse and send renewal reminders.

![Credential expiry radar](documentation/screenshots/credential-expiries.png)

### Line up the next assignment
Who is working where, until when, and which credentials run out on the way.

![Assignment timeline](documentation/screenshots/assignment-timeline.png)

<details>
<summary><b>More screens</b> (submittals, clients, calendar, messages, analytics, careers, pipelines)</summary>
<br>

| | |
|:---:|:---:|
| **Submittals**<br><img src="documentation/screenshots/submittals.png" alt="Submittals"> | **Clients**<br><img src="documentation/screenshots/client.png" alt="Client summary"> |
| **Calendar**<br><img src="documentation/screenshots/calendar.png" alt="Calendar"> | **Messages**<br><img src="documentation/screenshots/messages.png" alt="Messages"> |
| **Team analytics**<br><img src="documentation/screenshots/analytics.png" alt="Team analytics"> | **Careers page**<br><img src="documentation/screenshots/careers.png" alt="Careers page"> |
| **Pipeline workflow**<br><img src="documentation/screenshots/pipelines.png" alt="Pipeline configuration"> | |

</details>

## Engineering highlights

| Area | Approach |
|---|---|
| **Multi-tenancy** | Each company gets its own PostgreSQL schema and database role. Self-identification data lives in a separate schema again. |
| **Three API hosts** | ASP.NET Core APIs for the website, the mobile app and machine-to-machine integrations, each with its own authentication rules, over one shared service layer. |
| **Data integrity** | Append-only stage history and audit log, so reports describe what actually happened. |
| **Automated tests** | About 6,600 .NET tests and 4,000 website tests, including architecture and OpenAPI document checks. |
| **Clients** | Angular web app and a Flutter mobile app for recruiters and candidates. |
| **Operations** | Docker Compose deployment template, a seeder that builds realistic demo companies with months of history, and a scripted demo video pipeline. |
| **No black box** | Matching is rule-based and explains itself. There are no automated hiring decisions. |

## Architecture

```mermaid
flowchart LR
    web[Angular website] --> rest[RestApi :56186]
    mobile[Flutter app] --> mapi[MobileApi :56194]
    boards[Job boards] --> iapi[IntegrationApi :56190]
    rest --> core[Services.Core]
    mapi --> core
    iapi --> core
    core --> admin[(Admin schema)]
    core --> tenant[(Schema per tenant)]
    core --> docs[Document storage / S3]
```

| Folder | What's in it |
|---|---|
| [`src/`](src) | .NET backend, Angular website and Flutter app |
| [`deploy/`](deploy/README.md) | Docker Compose deployment template |
| [`demo/`](demo) | Scripted demo video pipeline |
| [`documentation/`](documentation) | Demo script, screenshots |

## Run it locally

> Some `Nullref.*` packages are not published publicly yet, so a fresh clone cannot build the backend. The [live demo](https://hirehub.cc/demo) is the easiest way to try HireHub.

<details>
<summary><b>Setup steps</b></summary>
<br>

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Node.js 24 and npm
- PostgreSQL 17
- The `Nullref.*` NuGet packages (see [`src/nuget.config`](src/nuget.config)). Most restore from `https://nuget.nullref.io`; `Nullref.Docuparse.*` is not published there yet and still comes from `C:\code\nullref-nuget`. The backend does not restore without them.

### 1. Configure

Create an empty PostgreSQL database named `hirehub`. Then add `appsettings.development.json` (git-ignored) to each of these projects under `src/`:

`Nullref.HireHub.DataStorage.Migrations` and `Nullref.HireHub.MockData.TestHarness`:

```json
{
  "ConnectionString": "Host=localhost;Database=hirehub;Username=postgres;Password=<your-password>"
}
```

`Nullref.HireHub.RestApi`:

```json
{
  "ConnectionString": "Host=localhost;Database=hirehub;Username=postgres;Password=<your-password>",
  "Jwt": {
    "SigningKey": "<random string, 32+ characters>",
    "CandidateSigningKey": "<a different random string, 32+ characters>"
  },
  "EmailOutboxPath": "C:\\hirehub\\email-outbox",
  "FakeAws": true
}
```

`FakeAws` stores documents on local disk, so no AWS account is needed. Candidate emails are written to the outbox folder as text files.

### 2. Create and seed the database

```bash
cd src
dotnet run --project Nullref.HireHub.DataStorage.Migrations
dotnet run --project Nullref.HireHub.MockData.TestHarness
```

The seeder creates two demo workspaces with months of history, and prints the demo logins.

> Re-running the seeder drops and re-creates the demo workspaces.

### 3. Start the API

```bash
dotnet run --project Nullref.HireHub.RestApi
```

It listens on http://localhost:56186, with Swagger at `/swagger`.

### 4. Start the website

```bash
cd Nullref.HireHub.Website
npm ci
npm start
```

Open http://localhost:4310. API calls are proxied to port 56186.

### Tests

```bash
# from src/
dotnet test Nullref.HireHub.slnx

# from src/Nullref.HireHub.Website
npm test
npm run lint
```

</details>

## Documentation

- [Developer guide and project map](src/AGENTS.md)
- [Integration API specification](INTEGRATION-API-SPEC.md)

## License

Copyright (c) 2026 Chris Davis. Free for noncommercial use under the [PolyForm Noncommercial License 1.0.0](LICENSE).
All other rights are reserved. **For commercial use, contact Chris Davis at [cdavis@nullref.io](mailto:cdavis@nullref.io).**
