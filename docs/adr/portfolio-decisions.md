# Architecture decisions for reviewers

These records describe the **current architecture rationale**. They explain the implemented design. Alternatives are engineering comparisons. The dated foundation decision and local MinIO decision retain their original history. [ADR 0001](0001-architecture.md) · [ADR 0002](0002-local-object-storage.md)

## 0003 — ASP.NET Core and the modular monolith

### Context

HTTP commands, Identity, EF transactions, SignalR and workers share the same order invariants.

### Problem

Splitting writes, audit and delivery across services would require another consistency protocol.

### Decision

Keep one ASP.NET Core host. Domain owns rules, Application owns contracts and Infrastructure implements persistence.

### Alternatives

Independent services per aggregate or a single web project with rules in endpoints.

### Trade-offs

One release and database simplify transactions. The host and workers share resources.

### Consequences

A reviewer can follow a command from endpoint to domain rule to commit in one repository.

### Limitations

SignalR uses a process-local connection registry. Multi-replica fan-out needs separate design and verification.

## 0004 — PostgreSQL and optimistic concurrency

### Context

Dispatch and mobile can both hold an editable snapshot while another actor moves or updates the order.

### Problem

Two individually valid assignments can overlap if availability is checked before either write commits.

### Decision

Use a shared schema, composite tenant foreign keys, an organization row lock for operational writes and an expected aggregate version.

### Alternatives

A separate database per tenant, last-write-wins updates or only a version column on each assignment.

### Trade-offs

The tenant lock makes aggregate and cross-order checks atomic. It can limit write throughput for a busy organization.

### Consequences

A stale command surfaces a conflict. Before/after audit, history and business data roll back together.

### Limitations

A successful small local workload does not establish a production capacity limit.

## 0005 — React admin and Expo React Native

### Context

Dispatchers need dense tables, calendar views and keyboard forms. Technicians need secure device storage and access to a downloaded visit.

### Problem

A browser session and a mobile session have different credential and lifecycle boundaries.

### Decision

Use React with React Router for the admin, Expo React Native with Expo Router for technicians, and one versioned API for both.

### Alternatives

One responsive browser client or separate native Android and iOS implementations.

### Trade-offs

Shared TypeScript tooling reduces duplication. Transport, persistence and interaction code remain platform-specific.

### Consequences

Web tests can exercise native browser focus. Mobile tests exercise SecureStore interfaces, real API calls and local queue semantics.

### Limitations

JavaScript export or a component render does not verify an installed native application.

## 0006 — SQLite and SQLCipher

### Context

The device must retain a downloaded order and its queued edits across process restarts.

### Problem

If a local update and its queue insert can split, a technician can see work the server will never receive. The cache also contains private operational data.

### Decision

Use one SQLite transaction for projection and outbox. Configure SQLCipher in the native build and keep the encryption key in SecureStore.

### Alternatives

Memory-only cache, unencrypted key-value persistence or serialization of the entire online query cache.

### Trade-offs

Transactions give ordering and recovery. Encryption adds native build requirements and key lifecycle management.

### Consequences

A scoped workspace can be locked or purged when a session changes. A stable operation ID survives a lost acknowledgement.

### Limitations

Offline access has a bounded lease. Real-device encryption, OS backup and process recovery await device acceptance.

## 0007 — Transactional outbox and SignalR

### Context

A committed status change should reach another dispatcher even if the web connection drops during the write.

### Problem

Publishing before commit can announce a rollback. Publishing only after returning from commit can lose the event on process failure.

### Decision

Write the durable event in the business transaction. Dispatch asynchronously and send an invalidation through SignalR. Clients read current state via the authorized API.

### Alternatives

Synchronous notification in the controller, client polling alone or a separate broker.

### Trade-offs

Dispatch adds latency and permits duplicate delivery. Durable state and stable IDs make interruption recoverable.

### Consequences

Reconnect reads repair missed invalidations. Push provider errors can retry independently of the order.

### Limitations

In-process connections constrain horizontal scaling. Provider acceptance and handset delivery are separate observations.

## 0008 — Private S3 storage and local MinIO

### Context

Order attachments must follow the same membership and assignment rules as their parent work order.

### Problem

Public object URLs could expose files after access changes. A database and an object store cannot share a PostgreSQL transaction.

### Decision

Use bounded, authenticated API streams, a private bucket and an operation reservation. Run a pinned MinIO build locally.

### Alternatives

Store bytes directly in PostgreSQL, issue public links or use a hosted provider for every developer.

### Trade-offs

The API spends bandwidth on downloads and must handle partial storage operations. Stable keys and operation IDs make retries consistent.

### Consequences

A failed write never exposes uncommitted metadata as ready. Object contents, database and key ring need coordinated recovery.

### Limitations

Community MinIO is archived. Hosted-provider operations and malware scanning are outside the portfolio verification.

## 0009 — OpenTelemetry and structured logs

### Context

Requests can finish long before their background delivery completes.

### Problem

An HTTP status alone cannot distinguish database latency, remote storage time and a backlog of committed events.

### Decision

Record bounded-cardinality measurements and W3C trace context for server and worker activity. Export to OTLP when configured.

### Alternatives

Provider-specific instrumentation, payload dumps or a dashboard inferred from request count alone.

### Trade-offs

Optional export keeps a local demo small. Instrumentation and exporter costs still need measurement.

### Consequences

Operators can trace an event to the originating request and distinguish readiness from liveness.

### Limitations

Local trace receiver and benchmark evidence do not verify a production collector, alert policy or SLO.
