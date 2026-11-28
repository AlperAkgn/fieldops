# Test FieldOps locally

The [Phase 8 results](phase-8-results.md) record a particular run and its platform. GitHub Actions tests the hosted checkout with Ubuntu and Chromium. The local E2E run uses installed Edge on Windows.

## Backend

Use a dedicated PostgreSQL instance with a disposable database administrator. Set `FIELDOPS_TEST_DATABASE` to its Npgsql connection string with `CREATE DATABASE` permission. Integration tests create and remove unique databases on that server. Set `ConnectionStrings__Database` and the local signing configuration as described in the [deployment guide](deployment.md) for EF tooling.

```powershell
dotnet tool restore
dotnet restore backend/FieldOps.slnx --locked-mode
dotnet build backend/FieldOps.slnx --configuration Release --no-restore
dotnet format backend/FieldOps.slnx --verify-no-changes --no-restore
dotnet ef migrations has-pending-model-changes --project backend/src/FieldOps.Infrastructure --startup-project backend/src/FieldOps.Api --configuration Release --no-build
dotnet test backend/FieldOps.slnx --configuration Release --no-build
```

The suite covers domain transitions, real migrations, auth and membership, tenant isolation, version and replay behavior, authorized object-storage boundaries and outbox recovery. The real MinIO and Mailpit round trips also run through Compose browser workflows.

To inspect local telemetry export, run the integration case named `OptionalOtlpExportsTracesAndMetricsWithoutSendingRequestValues` using the `--filter` option. It starts a local OTLP receiver and verifies that both signal types arrive without request values.

## Admin web

```powershell
npm ci
npm run web:lint
npm run web:typecheck
npm run format:check --workspace=@fieldops/admin-web
npm run web:test
npm run web:build
```

For Playwright use the disposable Compose setup in [CI](../.github/workflows/ci.yml) and its E2E overlay. Choose a separate project name, ports, PostgreSQL database and keys. With Vite and the HTTPS API running, set `FIELDOPS_E2E_API`, `FIELDOPS_E2E_MAIL` and `FIELDOPS_WEB_URL` to match the stack. Set `FIELDOPS_BROWSER_CHANNEL=msedge` for installed Edge. Then run `npm run test:e2e --workspace=@fieldops/admin-web`. The cases exercise keyboard focus, responsive widths, high latency, real version conflicts, SignalR and authorized MinIO upload and download.

## Technician mobile

```powershell
npm run mobile:lint
npm run mobile:typecheck
npm run format:check --workspace=@fieldops/mobile
npm run mobile:test
npm run mobile:check
npm run mobile:export
npm run mobile:smoke
```

Run `npm run test:integration --workspace=@fieldops/mobile` against the disposable stack using `FIELDOPS_MOBILE_TEST_API`, `FIELDOPS_MOBILE_TEST_MAIL` and `NODE_EXTRA_CA_CERTS` for local TLS. These checks cover real HTTP, PostgreSQL, offline receipts and session behavior. Android/iOS JavaScript export and Metro smoke do not launch a native binary. Physical acceptance remains **DEFERRED / NOT VERIFIED**.

## Infrastructure and dependencies

Validate with `docker compose config --quiet`. Start and probe the disposable stack, rerun the migration task and run `infrastructure/scripts/smoke-web-auth.py` with its TLS CA and isolated API/Mailpit URLs. Run this smoke with ordinary rate limits before applying the E2E overlay. The workflow identifies the exact checks and setup. Use `npm audit --audit-level=high` for CI's threshold and capture the full and `--omit=dev` JSON reports for the security record.
