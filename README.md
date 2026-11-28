# FieldOps

FieldOps is a field service engineering portfolio. A dispatcher schedules a repair in a React dashboard. A technician can lose connectivity halfway through the visit, finish a checklist locally and reconnect after someone else has edited the work order. FieldOps has to decide which changes can be applied, which need a human decision and who is allowed to see the result.

[Run the local demo](#quick-start) · [Follow one service visit](docs/demo-walkthrough.md) · [Explore the architecture](docs/architecture.md) · [Read the verification report](docs/phase-8-results.md)

![FieldOps dispatch overview showing the synthetic Relay workspace](docs/assets/admin-dashboard.png)

## The problem

Dispatch, asset history and field notes must describe the same visit even when connectivity is unreliable. A duplicate Complete command, an overlapping booking or a note delivered to another organization can all produce plausible-looking screens backed by incorrect data.

## Key capabilities

| For dispatch | For technicians | For reviewers |
| --- | --- | --- |
| Manage customers, sites and equipment. Schedule work, query capacity and review justified overrides. | Open assigned work, record service notes, update required checklist items and review pending offline changes. | Inspect actor, version and history. Reproduce a conflict, a replayed operation and a private file round trip. |

## Technology stack

ASP.NET Core 10 and EF Core use PostgreSQL 18 for Identity, tenant data and transactional workers. React 19 and TypeScript power the Vite web app. Expo SDK 58 and React Native 0.88 use SecureStore and SQLite/SQLCipher. Docker Compose runs the API, migration job, database, Mailpit and local MinIO.

## System architecture

Both clients use one API. PostgreSQL owns committed state. SignalR tells clients when to read again. The mobile database holds a scoped working copy. [System diagram and component map](docs/architecture.md) · [Ten sequence diagrams](docs/workflow-sequences.md)

## Backend architecture

Domain owns the work-order state machine. Application defines use cases and contracts. Infrastructure implements storage, session validation and transaction boundaries. API wires them together and enforces endpoint policies. An organization row lock serializes overlapping scheduling decisions. [Database model](docs/database.md)

## Web admin dashboard

The dashboard joins dispatch, asset records, availability, comments and audit history. Open forms retain their original order version so a live refresh cannot silently rebase an edit. [Web screenshots](docs/demo-walkthrough.md#screenshots)

## Technician mobile application

Technicians see the work assigned to them. They can download an order, record work and monitor synchronization. The device opens navigation with the service address. [Mobile setup and native validation boundary](docs/mobile.md)

## Offline-first synchronization

A supported edit and its outbox entry commit together in encrypted SQLite. The server verifies the operation ID and payload, enforces the aggregate version and records the receipt with the write. After a conflict the user can review the local work and current server state. [Sync protocol](docs/offline-sync.md)

## Real-time collaboration

A committed work-order event wakes authorized clients. Each client refreshes the affected queries through the API, including after reconnect. Workspace switches clear the old scope. [Live update sequence](docs/workflow-sequences.md#7-signalr-live-update)

## Authentication and multi-tenant security

Web sessions use a Secure HttpOnly refresh cookie, origin checks and CSRF protection. Native sessions hold the refresh credential in SecureStore. Current membership, resource checks, query filters and tenant-composite foreign keys protect organization boundaries. [Security design](docs/security.md)

## Transactional outbox and reliability

A work-order write and its event commit together. Workers retry delivery after a provider outage. Stable event IDs support deduplication when a worker sends successfully and stops before acknowledging delivery. [Operations and recovery](docs/operations.md)

## Attachments and object storage

Authorized users upload private work-order attachments through the API. Size, content signatures, operation IDs and stored hashes are checked. Downloads pass through a fresh resource check. Local MinIO implements the S3 contract. [Storage decision](docs/adr/0002-local-object-storage.md)

## Scheduling and timezone handling

Dispatch enters local times in the workspace's IANA time zone. UTC instants and half-open intervals allow adjacent bookings. Overlaps require an explicit reason, preserved alongside the schedule or assignment change.

## Observability and performance

Structured logs carry correlation IDs. OpenTelemetry instruments requests, database work and worker delivery. A matched local 160-event test measured dispatch p95 at 487 ms after batching, down from 5,334 ms. The measurement is specific to that workload. [Benchmark conditions](docs/phase-7-quality-gate-remediation.md) · [Signal reference](docs/operations.md)

## Quick start

From a fresh clone, use PowerShell 7, Docker with a local Linux engine, .NET SDK 10.0.4xx, Node 24.21.0 and npm 11. The launcher creates a dedicated local database and private per-install credentials.

```powershell
npm ci
pwsh -File infrastructure/demo/portfolio.ps1 up
pwsh -File infrastructure/demo/portfolio.ps1 web
```

Open **https://localhost:5188** and sign in as **owner@relay.example**. Use the password in the ignored local settings file. The API uses the same local certificate on port 5488. Follow the certificate trust instructions before signing in. [Local setup, credentials and troubleshooting](docs/local-development.md)

## Demo walkthrough

Follow a pump inspection from customer record to assigned technician, checklist and audit entry. Use two browser profiles to watch an update and reproduce a version conflict. [Step-by-step demo and gallery](docs/demo-walkthrough.md)

## Automated testing

The suite combines pure domain tests, real PostgreSQL integration, browser workflows, mobile component tests, SQLite contracts and HTTPS integration. Edge tests exercise live updates, focus restoration and explicit conflict recovery. [Commands and environment](docs/testing.md) · [Latest local results and hosted baseline](docs/phase-8-results.md)

## Architecture documentation

Start with the [component map](docs/architecture.md), [decision records](docs/adr/portfolio-decisions.md), [ER diagram](docs/database.md) and [API contracts](docs/api.md). The [interview guide](docs/interview-guide.md) includes a short pitch and a longer engineering walkthrough.

## Security and known limitations

Physical Android/iOS validation is **DEFERRED / NOT VERIFIED**. Real push delivery, native PDF viewing, multi-replica SignalR and production performance remain unverified. The npm High threshold and Moderate tooling findings are documented with dates and scope. [Security and limitations](docs/security.md#portfolio-verification-boundary)

## Project status

The local portfolio demo is the release target. Production deployment was not requested. [Phase 8 report](docs/phase-8-results.md) · [Implementation history](docs/implementation-status.md)
