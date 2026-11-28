# FieldOps workflow sequences

Arrows describe the current command and delivery boundaries. Examples omit routine authentication on individual requests. See the [module map](architecture.md) for ownership and the [API contracts](api.md) for routes.

## 1. Login and token rotation

```mermaid
sequenceDiagram
    actor User
    participant Web
    participant API
    participant DB as PostgreSQL
    User->>Web: Sign in to a workspace
    Web->>API: Obtain CSRF token, submit credentials with origin
    API->>DB: Verify account and membership, create session and hashed credential
    API-->>Web: Memory access token and Secure HttpOnly refresh cookie
    Web->>API: Refresh with cookie, CSRF token and origin
    API->>DB: Consume credential and persist replacement atomically
    alt Previously consumed credential
        API->>DB: Revoke session family
        API-->>Web: Authentication error
    else Active session
        API-->>Web: New access token and replacement cookie
    end
```

Native clients use the native transport and SecureStore for their refresh credential. [Identity service](../backend/src/FieldOps.Infrastructure/Identity/IdentityService.cs)

## 2. Work order creation

```mermaid
sequenceDiagram
    actor Manager
    participant API
    participant DB as PostgreSQL
    Manager->>API: Create order with customer, location and optional asset
    API->>DB: Lock organization row and revalidate session and references
    API->>DB: Insert draft v1, history, audit and durable event
    Note over DB: Database trigger advances the tenant sync position
    DB-->>API: Commit
    API-->>Manager: New order ID and version
```

[Work-order service](../backend/src/FieldOps.Infrastructure/WorkOrders/WorkOrderService.cs)

## 3. Work order status transition

```mermaid
sequenceDiagram
    actor Technician
    participant API
    participant Order as Domain aggregate
    participant DB
    Technician->>API: Complete assigned order with expected version
    API->>DB: Lock, check actor, load order and required checklist state
    API->>Order: Execute Complete
    alt Invalid state or unfinished required item
        Order-->>API: Domain rejection
        API-->>Technician: Actionable error
    else Allowed
        API->>DB: Commit new state, actual end, history, audit and event
        API-->>Technician: Completed order and new version
    end
```

[Transition rules](../backend/src/FieldOps.Domain/WorkOrders/WorkOrder.cs)

## 4. Optimistic concurrency and 409

```mermaid
sequenceDiagram
    participant Editor
    participant Owner
    participant API
    Editor->>API: Read order v9 and open form
    Owner->>API: Update v9
    API-->>Owner: Committed v10
    alt Editor has already observed v10
        Editor->>Editor: Preserve draft and show local conflict
    else Editor still has v9
        Editor->>API: Submit expectedVersion 9
        API-->>Editor: HTTP 409 work_order_version_conflict
    end
    Editor->>API: Explicit reload
    API-->>Editor: Current order for review
```

[Web mutation coordinator](../apps/admin-web/src/api/work-order-state.ts)

## 5. Offline mutation and synchronization

```mermaid
sequenceDiagram
    actor Technician
    participant App
    participant SQLite
    participant API
    participant DB
    Technician->>App: Check a downloaded item without connectivity
    App->>SQLite: Commit local edit and ordered operation together
    App->>API: On reconnect push ID, base version and payload
    API->>DB: Revalidate session and assignment, inspect receipt
    alt Previously applied matching operation
        API-->>App: Original acknowledgement
    else New applicable operation
        API->>DB: Commit write and receipt within one transaction
        API-->>App: Applied version
    else Stale or unauthorized
        API-->>App: Conflict or denial, block dependent operations
    end
    App->>API: Pull authorized changes with scoped cursor
    App->>SQLite: Reconcile snapshot, queue and progress
```

[Offline protocol and conflict choices](offline-sync.md)

## 6. Transactional outbox dispatch

```mermaid
sequenceDiagram
    participant API
    participant DB
    participant Worker
    participant Hub
    API->>DB: Commit work order, audit and event in one transaction
    Worker->>DB: Select due committed events
    Worker->>Hub: Publish invalidation to eligible connections
    alt Delivery succeeds
        Worker->>DB: Record delivery
    else Delivery fails
        Worker->>DB: Record attempt and next retry or dead letter
    end
```

An interruption after a send and before acknowledgement can repeat delivery. [Dispatcher](../backend/src/FieldOps.Infrastructure/Collaboration/CollaborationDispatcher.cs)

## 7. SignalR live update

```mermaid
sequenceDiagram
    participant Worker
    participant Hub
    participant Client
    participant API
    Client->>Hub: Connect with valid session
    Worker->>Hub: Work order changed
    Hub-->>Client: Authorized event ID and change metadata
    Client->>Client: Deduplicate event and invalidate scoped queries
    Client->>API: Re-read authorized data
    API-->>Client: Current detail, checklist and activity
    Note over Client,API: Reconnect also triggers a read
```

[Web invalidation logic](../apps/admin-web/src/api/realtime.ts)

## 8. Push notification delivery and receipt

```mermaid
sequenceDiagram
    participant DB
    participant Worker
    participant Expo
    Worker->>DB: Read due delivery and eligible registered device
    Worker->>Expo: Send minimal notification
    Expo-->>Worker: Ticket or rejection
    Worker->>DB: Persist ticket or retry outcome
    Worker->>Expo: Query receipt for stored ticket
    Expo-->>Worker: Pending, accepted or rejected
    Worker->>DB: Save outcome, retry or retire matching invalid registration
```

A provider receipt cannot establish handset presentation. Provider responses are exercised with test adapters. [Expo adapter](../backend/src/FieldOps.Infrastructure/Collaboration/ExpoPushProvider.cs)

## 9. Authorized attachment upload and download

```mermaid
sequenceDiagram
    participant Client
    participant API
    participant DB
    participant Store as Private bucket
    Client->>API: Upload with operation ID and filename
    API->>DB: Check resource access
    API->>API: Bound size, inspect signature and hash content
    API->>DB: Reserve operation and validate identity of a retry
    API->>Store: Put validated bytes under generated object key
    API->>DB: Commit ready metadata and audit
    API-->>Client: Attachment identifier
    Client->>API: Download through authorized order
    API->>DB: Check visibility and ready metadata
    API->>Store: Open private object
    API-->>Client: Stream content under bounded reads
```

[Attachment service](../backend/src/FieldOps.Infrastructure/Collaboration/AttachmentService.cs)

## 10. Scheduling conflict and override

```mermaid
sequenceDiagram
    actor Manager
    participant UI
    participant API
    participant DB
    Manager->>UI: Propose workspace-local start and end
    UI->>API: Submit UTC interval and opening version
    API->>DB: Lock workspace and check technician overlaps
    API-->>UI: Conflict where an assignment overlaps
    Manager->>UI: Review conflict and enter override reason
    UI->>API: Submit authorized override
    API->>DB: Recheck, commit times, before/after audit and reason
    API-->>UI: New version and interval
```

The second command can still fail if another change has advanced the version. [Scheduling service](../backend/src/FieldOps.Infrastructure/WorkOrders/WorkOrderService.cs)
