# FieldOps interview guide

## 60–90 seconds

FieldOps models a service visit from scheduling through field execution. The web dashboard lets a manager attach an asset, find an available technician and define the checklist. The technician can download that work and record changes offline. The interesting problem is keeping those views consistent when another dispatcher changes the order during an outage.

ASP.NET Core hosts one modular backend. PostgreSQL commits each valid change with its audit and delivery record. An expected work-order version catches stale edits. An organization row lock makes an availability check and the corresponding write atomic. On mobile, an edit and its queue entry share a SQLite transaction. A stable operation ID lets the server return the original receipt if a response was lost. SignalR prompts a fresh authorized read after a commit or reconnect. Real PostgreSQL and browser tests exercise those paths. Device acceptance and production delivery remain separate validation work.

## 5–10 minute walkthrough

| Time | Show or explain | Evidence |
| --- | --- | --- |
| 0:00–1:00 | Open the seeded workspace. Follow a work order from customer and asset to the technician. Explain why there is one version for the order and related changes. | [Demo](demo-walkthrough.md) |
| 1:00–2:00 | Draw the four backend layers. Explain the ASP.NET Core choice through Identity, DI, endpoint policies, EF transactions and SignalR in one host. Trace one command from API to domain rule to PostgreSQL. | [Architecture](architecture.md) |
| 2:00–3:00 | Put role and tenant membership on the board. Explain current session validation, rotating hashed refresh tokens and family reuse detection. Compare browser cookie/CSRF with native SecureStore. Mention resource authorization and database relationships. | [Security](security.md) |
| 3:00–4:30 | Use two editor snapshots. Explain what the server does when expected version is stale. Show how the organization lock also closes the availability check race across orders. A legitimate override preserves the previous plan and reason. | [Sequences 4 and 10](workflow-sequences.md#4-optimistic-concurrency-and-409) |
| 4:30–6:00 | Walk through a checklist edit while offline. Local commit includes the queue entry. If response is lost, the same operation ID and payload receive the same ack. A conflicting version blocks dependent edits until the user reviews it. Pull reconciles current authorization. | [Offline sync](offline-sync.md) |
| 6:00–7:30 | Follow a committed outbox event to SignalR and a push ticket. Discuss duplicate delivery after an interrupted acknowledgement. PostgreSQL loss makes readiness fail while liveness stays independent. A MinIO outage affects attachment calls and is handled with bounded I/O and retryable reservations. | [Operations](operations.md) |
| 7:30–9:00 | Show a test run and the local benchmark scope. Discuss the tenant lock's throughput trade-off, process-local fan-out, mobile device verification and the difference between push receipts and handset delivery. | [Test evidence](phase-8-results.md) |

The examples describe repository behavior and verified tests. Use the dates and scope in the linked reports when discussing measured results.
