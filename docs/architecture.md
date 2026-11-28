# Architecture

A service visit is one versioned work order shared by dispatch and an assigned technician. Its status, checklist and assignment must agree across clients. FieldOps puts those rules behind one API and uses durable events to move changes across process and network boundaries.

## System and dependency direction

```mermaid
flowchart LR
    Web[React admin] -->|HTTPS| API
    Mobile[Expo technician app] -->|HTTPS| API
    Mobile <--> Local[(SQLite with SQLCipher)]
    subgraph Compose[Local Docker Compose]
        subgraph Process[ASP.NET Core API process]
            API[HTTP endpoints] --> Contracts[Application contracts]
            Contracts --> Domain[Domain rules]
            API --> Infra[Infrastructure services]
            Infra --> Contracts
            Infra --> Domain
            Workers[Background workers]
            Hub[SignalR hub]
            Telemetry[OpenTelemetry]
        end
        Infra --> DB[(PostgreSQL)]
        Infra --> Objects[Private MinIO bucket]
        DB --- Outbox[Transactional outbox tables]
        Outbox --> Workers
        Workers --> Mail[Mailpit SMTP]
        Workers --> Hub
    end
    Workers --> Push[Expo push tickets and receipts]
    Hub --> Web
    Hub --> Mobile
    API --> Telemetry
    Workers --> Telemetry
    Telemetry -. optional export .-> OTLP[OTLP receiver]
```

The API is the composition root. Application depends on Domain. Infrastructure implements Application contracts. Domain has no EF, Identity or HTTP dependency. SignalR, telemetry and the workers execute in the API process. PostgreSQL stores the outbox in the same transaction as business data. The diagram shows optional external endpoints for push and telemetry. [Ten workflow sequences](workflow-sequences.md)

## Component map

| Module | Owns | Collaborates with |
| --- | --- | --- |
| Authentication | Identity verification, hashed refresh credentials, family rotation and revocation | Membership and session validation on later requests |
| Organizations | Workspaces, memberships, invitations and last-owner rule | Policy handlers resolve the actor and current role |
| Authorization | Named policies, tenant/resource checks, EF filters and write guards | Composite foreign keys enforce ownership across related rows |
| Customers and locations | Contact records and service addresses | Assets and work orders must reference the same customer and site |
| Assets | Equipment identity, category and service history | Work orders reference the serviced asset |
| Work orders | Versions, legal transitions, start/end times, action history and audit | Assignment, availability and required-checklist checks |
| Checklists and comments | Versioned templates, copied items, completion and visibility | Changes participate in work-order concurrency |
| Scheduling | Half-open UTC intervals, assignments, overlap checks and reasoned overrides | Organization write lock and structured audit |
| Collaboration | Committed events, scoped SignalR invalidation and reconnect reads | Clients query the API for current data |
| Attachments | Reservations, verified content, private object keys and ready state | Authorized access to the order and bounded S3 streams |
| Notifications | Scoped inbox, device registration, push tickets and receipts | Dispatcher applies retry policy independently of the order write |
| Offline sync | Ordered local writes, receipt deduplication, authorized changes and cursors | SQLCipher and SecureStore on mobile, PostgreSQL server authority |
| Observability | Correlated logs, bounded health checks, traces and metrics | Request, query, storage and dispatcher instrumentation |

## Persistence and transaction model

Use EF Core Code First with the Npgsql provider and PostgreSQL. Match the EF Core and Npgsql major release; [Npgsql's EF Core 10 release notes](https://www.npgsql.org/efcore/release-notes/10.0.html) confirm the provider line. Lock exact resolved packages and use a local EF CLI tool.

Phase 0's initial migration is an empty application schema baseline that establishes EF migration history. It does not introduce a fake business record or bring Phase 1 entities forward. Migrations run explicitly as a deployment/development operation, rather than being applied by every API replica during startup.

Each operational command owns a transaction. It acquires the current organization's PostgreSQL row lock, revalidates the actor, and commits business changes, audit and status history together. The same lock serializes catalog archive checks, assignment/reschedule checks and membership changes in that organization. Separate organizations can write concurrently. The coarse lock keeps Phase 2 invariants straightforward and may warrant finer partitioning after workload measurements. Read queries project DTOs with bounded, stable pagination. Work-order commits also advance the change feed. Sync commands persist their receipts, and workers publish committed events. [PostgreSQL row-level locks](https://www.postgresql.org/docs/18/explicit-locking.html#LOCKING-ROWS)

Scheduling and assignment audit compares allowlisted PostgreSQL snapshots before mutation and after the business saves, while the organization lock and transaction remain active. The audit insert and commit follow those saves. Failure rolls back the entire transaction. Typed immutable metadata is serialized into one nullable jsonb column, and audit rows are append-only through EF guards and a database trigger. [Npgsql JSON mapping](https://www.npgsql.org/efcore/mapping/json.html)

## Tenant and authorization design

Shared database and shared schema are the initial operating model. User identity is global; role/status are organizational membership facts. An active tenant is validated against the authenticated user's current membership and bound to the request. Token tenant claims alone do not prove current membership or permissions after deactivation.

Enforcement combines authenticated policies, explicit tenant-scoped queries, EF query filters, write guards that stamp/check TenantId, resource checks, and database composite tenant foreign keys. EF filters are useful defaults but can be bypassed and do not replace the other layers; see [EF Core query filters](https://learn.microsoft.com/en-us/ef/core/querying/filters). Background workers use explicit validated tenant/actor context and do not inherit arbitrary web request state. Storage, sync cursors, notification devices, and SignalR audiences obey the same boundary.

## Client architecture

Use npm workspaces with independent applications and a committed lockfile. Do not force React Native and React DOM to use incompatible versions for superficial monorepo uniformity. Follow Expo's SDK-compatible native package set; see the [Expo compatibility matrix](https://docs.expo.dev/versions/latest/).

TanStack Query owns remote server state. React Router and Expo Router own navigation. Web forms use React Hook Form and Zod. Native offline reads and pending edits are scoped to the current user and workspace.

Phase 0 screens expose real API health and useful connection/error feedback. They do not pretend that login, work orders, metrics, or sync exist. Mobile API origins must be reachable from the physical device; `localhost` addresses the device itself.

## Runtime, errors, and operations

Separate process liveness from PostgreSQL readiness. Readiness uses bounded database connection/command timeouts and drives the Docker API healthcheck. Health output must not include database addresses, exception details, or secrets; the [ASP.NET Core health checks guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0) explains their separate roles. Development OpenAPI describes the health probes and the versioned product routes under `/api/v1`.

Use ProblemDetails for safe errors and structured technical logs with request correlation. Never log request bodies or authentication credentials by default. Request logs include the operation, outcome, duration and authenticated tenant ID when available. Keep business audit records independent of application logs.

The API validates JPEG, PNG and PDF uploads and writes the bytes to a private S3-compatible bucket (MinIO in local Compose). PostgreSQL tracks the reservation and exposes it to readers only after the upload commits as ready. For each download the API checks access to the work order before streaming the original bytes. The admin web uses that same authorized response for image previews and file downloads. [Attachment routes](api.md#phase-6-collaboration-routes) · [Local MinIO decision and upstream limitation](adr/0002-local-object-storage.md)

Docker Compose runs the local API and its dependencies. CI restores locked dependencies and runs backend build/format/tests plus client lint/typecheck/build/tests. External cloud deployment, push credentials, production email, backups, and release signing require later operational setup. [deployment.md](deployment.md) documents the actual local commands and boundaries.

## Alternatives and evolution

Microservices would add deployments, distributed consistency, and tenant context propagation without a current scaling need; keep the modular monolith. EF already supplies unit-of-work/change-tracking behavior, so avoid a generic repository wrapper. Redis, background-job frameworks, and additional infrastructure require measured or concrete needs. See [ADR 0001](adr/0001-architecture.md) for accepted choices and consequences.

## Phase 3 admin web

The React application uses declarative React Router routes, TanStack Query for server state, React Hook Form/Zod for forms and a small accessible component system styled with Tailwind/CSS variables. The system includes native modal dialogs, reusable validation/error states, paged lookup selectors, server-side tables, responsive navigation and light/dark themes. Charts are lazy-loaded separately from the main application bundle.

Features are organized under `apps/admin-web/src/pages`, with shared transport/contracts/session helpers under `api` and reusable primitives under `components`. The API client owns memory-only credentials, serialized cookie operations, CSRF, cancellation and tenant-generation checks. Pages contain no direct refresh-token handling. Work-order mutations carry the latest aggregate version and require user retry after conflicts; archive operations preserve service history.

The Phase 3 reporting additions were `IReportingReader` in Application, its EF implementation in Infrastructure, and policy-protected read endpoints in API. Domain rules and the Phase 1/2 write transaction boundaries are unchanged. Aggregate reports use PostgreSQL repeatable read so counts and charts describe one committed snapshot. Technician lookup deliberately exposes fewer fields than owner-only membership administration.

Phase 3 delivered daily/weekly scheduling and bounded operational reports. Phase 6 extends those workflows with live refresh, workspace time zones, reschedule proposals and additional metrics.

The Phase 3 quality-gate remediation adds a scoped work-order write coordinator. Parent actions, checklist/comments and scheduling/assignment forms share aggregate pending state and a QueryClient-local write lock. Acknowledged server versions update detail/checklist cache before selective refetch; controls remain pending through reconciliation. Dialogs retain their edit snapshot, and a stale command is rejected rather than upgraded to another actor's version. A user explicitly reloads and retries real conflicts. The backend optimistic-concurrency and transaction contracts are unchanged. Offset-array member/invitation lists use one lookahead record to determine Next without fabricating totals.

## Phase 4 technician mobile

Expo Router protects sign-in, authenticated tabs and Technician-only work-order routes. A framework-independent `MobileSession` owns serialized credential operations and a native `SecureStore` adapter supplies protected persistence. Access tokens and TanStack Query data stay in memory. Origin-bound refresh records use a crash/interruption marker before rotation; ambiguous outcomes require login rather than credential replay. Identity/workspace/role changes cancel/clear query scope and reject late responses. Native JSON authentication remains separate from the browser cookie/CSRF transport.

`TechnicianApi` uses the existing API DTOs/endpoints and never supplies a tenant authority. The backend revalidates active membership and resource assignment. Every aggregate writer shares pending state and a per-QueryClient lock, acknowledges root/checklist versions, and refetches before enabling subsequent writes. A real conflict retains the edit snapshot/input until explicit reload. Native API/driver details are confined to transport/runtime; screen UI owns only filters, form drafts and confirmation snapshots. No backend, schema, transaction or authorization changes were needed. [Mobile behavior and verification](mobile.md)

## Phase 6 collaboration

Work-order events commit with the corresponding business change and audit. A scoped PostgreSQL dispatcher locks committed rows and publishes minimal SignalR invalidations to active, revalidated connections. Query clients recover through API reads and mobile sync. The connection registry is process-local. Multi-replica fan-out needs a deployment-level backplane or equivalent design before scaling.

Inbox notifications and provider delivery state are durable PostgreSQL records. Expo push on a configured build carries a generic message and opaque notification ID. Private files use a separate attachment lifecycle and an S3-compatible adapter. File bytes stay outside Postgres. [Configuration, verification and limitations](phase-6-results.md)
