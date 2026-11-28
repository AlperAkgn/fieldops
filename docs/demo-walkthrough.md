# Demo walkthrough

Start the [local portfolio workspace](local-development.md). Each account below belongs to the synthetic Relay Field Services workspace and uses its per-install password. Keep the seed for the gallery and use new records for this walkthrough.

| Step | Action | Expected result | Technical explanation | What it demonstrates |
| --- | --- | --- | --- | --- |
| 1. Start | Run the two portfolio launcher commands after `npm ci`. Open HTTPS readiness. | The API reports Healthy. The migration job has exited. | Compose waits on database, migration and service health. The seeder commits after migration. | Repeatable setup |
| 2. Sign in | Use `owner@relay.example` at port 5188. | Overview shows Relay Field Services and populated counts. | The session binds role and tenant membership. A secure refresh cookie backs the in-memory access token. | Tenant-aware authentication |
| 3. Add a customer | In Customers, choose **Add customer**, select Business, and create **Beacon Relay Lab**. Open it and add a service location with a fictional address and city. | The customer detail lists the site. | The site belongs to a customer in the current tenant. Archiving keeps referenced history. | Catalog integrity |
| 4. Register equipment | In Assets, add **Demo circulation pump** with code **DEMO-PUMP-01**, choosing the previous customer and site. | The asset can be found by name or code. | The service location and customer must match. | Relational asset tracking |
| 5. Create and schedule | Create **Beacon pump inspection** with that customer, site and asset. Open **Schedule work order** and choose an unused one-hour slot tomorrow in UTC. | Draft becomes Scheduled and appears in Team schedule. | The API stores UTC instants and honors the workspace time zone. | Versioned scheduling |
| 6. Assign | In **Assign technicians**, choose River Moss and save with River as primary. | The order becomes Assigned and has a named primary technician. | The API checks membership and overlapping intervals while holding the workspace lock. | Resource-scoped dispatch |
| 7. Apply checklist | Select **Service visit inspection** and apply it. | Three items appear, two required. | The work order owns item snapshots with their source template version. | Reproducible procedure |
| 8. Start and check | Start the order. Attempt Complete before checking both required items and inspect the error. Check those items and leave the order In Progress for the next steps. | Required items prevent premature completion. | Domain rules evaluate required items inside the status transaction. | State machine and business validation |
| 9. Show a conflict | Open the same order as `dispatch@relay.example` in a separate browser profile and open Edit. Save a different description as Owner. Submit the open Manager form. | A conflict appears with the unsaved draft. Explicit Reload exposes the current version. | A live read can trigger the client guard. Otherwise the stale command gets a server 409. The browser regression gates reads to exercise the real 409. | No silent overwrite |
| 10. Observe live collaboration | Keep both profiles on the order and post a technician-visible comment in one. | The other profile shows it after a live invalidation without a manual page reload. | The worker reads the committed event and SignalR prompts tenant-scoped queries. | Post-commit delivery |
| 11. Upload and download | Upload a synthetic PNG or small PDF in **Attachments**, then use its view/download controls. | The authorized account reads the file from the order. | The API validates content and authorizes the request before streaming to or from a private bucket. | Private storage end to end |
| 12. Inspect history and reports | Complete the order. Open **Status history**, **Audit history** and **Reports**. | Status history shows the transitions and actor. Audit records the actions. Reports include the completed order in the selected range. | Business history commits with state. Reports use a consistent PostgreSQL read snapshot. | Traceability |
| 13. Inspect operations | Run `pwsh -File infrastructure/demo/portfolio.ps1 logs`. Compare an API response correlation ID with its request log. For a local export example, run the OTLP integration test. | Structured request logs show route, timing and outcome. The test captures exported traces and metrics. | OTLP is optional and sends signals when a receiver is configured. | Operational diagnosis |
| 14. Demonstrate offline behavior | Use the [offline and API tests](testing.md#technician-mobile) alongside the [sync sequence](workflow-sequences.md#5-offline-mutation-and-synchronization). | Duplicate replay returns the existing receipt. A stale operation remains a resolvable conflict. | The local queue preserves stable identifiers. The server validates versions and current access. | Recovery without duplicate application |

The browser suites cover the core workflow, real 409, live reads, attachment round trip and role boundaries. [Verification evidence](phase-8-results.md)

## Screenshots

Captured in Edge from the running React app and PostgreSQL-backed synthetic portfolio seed. The calendar uses the day the seed was first created.

| Screen | What to look for |
| --- | --- |
| [Dispatch overview](assets/admin-dashboard.png) | Current order counts, recent activity and team capacity |
| [Work orders](assets/work-orders.png) | Status and priority across the service queue |
| [Order detail](assets/work-order-details.png) | Asset, assignment, planned interval and execution actions |
| [Customers](assets/customers.png) | Customer directory and active business records |
| [Assets](assets/assets.png) | Asset codes, category and service locations |
| [Checklist](assets/checklist.png) | Required and optional inspection items |
| [Scheduling](assets/scheduling.png) | Workspace week and technician assignments |
| [Collaboration](assets/collaboration.png) | Technician-visible comment and activity tabs |
| [Reports](assets/reports.png) | Date filters and order distribution |
