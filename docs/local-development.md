# Local development

Use a fresh checkout with PowerShell 7, Docker Compose v2 with a **local Linux engine**, Node 24.21.0, npm 11 and a .NET 10.0.4xx SDK (10.0.401 or newer in the same feature band). Use the package manifest and lockfile for the Expo version. Edge is useful for the browser regression suite. [Deployment settings and tool versions](deployment.md)

## Start the portfolio workspace

From the repository root:

```powershell
npm ci
pwsh -File infrastructure/demo/portfolio.ps1 up
pwsh -File infrastructure/demo/portfolio.ps1 web
```

The first command installs the locked npm workspace. The second validates Compose, builds the API and MinIO, waits for PostgreSQL, applies EF migrations, waits for the API, and runs the demo seeder. The first image build needs access to the pinned image registries, NuGet and Go modules. The last command runs Vite in the foreground.

| Address | Service |
| --- | --- |
| [https://localhost:5188](https://localhost:5188) | Admin web |
| [https://localhost:5488/health/ready](https://localhost:5488/health/ready) | HTTPS API and migration readiness |
| [http://127.0.0.1:5088/health/live](http://127.0.0.1:5088/health/live) | API process liveness |
| [http://127.0.0.1:8088](http://127.0.0.1:8088) | Mailpit inbox |
| `127.0.0.1:5588` | Dedicated demo PostgreSQL |
| `127.0.0.1:9088` / `127.0.0.1:9089` | MinIO API / console |

### Trust HTTPS for the browser

The launcher generates a localhost certificate and private key under `artifacts/portfolio/`. For a manual browser walkthrough, import **only** `localhost.crt` into a local trust store you control. Windows supports Current User → Trusted Root Certification Authorities. On macOS use Keychain Access, and on Linux follow the selected browser's CA store instructions. Close and reopen the browser if needed. Remove this local trust entry when done. The `.pfx` stays in the local working directory.

Python and clients that accept a CA file can trust that certificate per process. For example:

```powershell
python -c "import ssl,urllib.request; ctx=ssl.create_default_context(cafile='artifacts/portfolio/localhost.crt'); print(urllib.request.urlopen('https://localhost:5488/health/ready',context=ctx).status)"
```

### Sign in to the demo

Read `FIELDOPS_DEMO_PASSWORD` from the ignored `artifacts/portfolio/local.json`. This randomly generated credential is shared by the five synthetic accounts for that one local install.

| Role | Email |
| --- | --- |
| Owner | `owner@relay.example` |
| Manager | `dispatch@relay.example` |
| Technician | `river@relay.example` |
| Technician | `kit@relay.example` |
| Technician | `sage@relay.example` |

The seed uses the dedicated `fieldops_portfolio` database in a `fieldops-portfolio-…` Compose project derived from this checkout path and requires its PostgreSQL marker. Initialization requires a fresh database and commits fixtures together. Subsequent runs preserve the workspace. Keep the local settings with its volumes so the demo can restart with the same password and keys.

### Start Expo development

```powershell
npm run mobile:start
```

Expo can serve the JavaScript development bundle. A native development build needs the Expo-compatible toolchain and SQLCipher support. Set `EXPO_PUBLIC_API_BASE_URL` to a trusted HTTPS origin reachable from the target. The portfolio API binds to loopback, so a physical phone needs a separate authorized development setup. [Mobile configuration](mobile.md) · [Android validation handoff](phase-4-android-validation.md)

### Stop or diagnose

Stop Vite with Ctrl+C. Stop services while retaining the demo records with `pwsh -File infrastructure/demo/portfolio.ps1 stop`.

- **Port conflict.** Check for a running portfolio service or other listener on the listed demo ports. Leave existing development services on their normal ports.
- **Readiness fails.** Run `pwsh -File infrastructure/demo/portfolio.ps1 logs` to inspect the API and migration tasks. The migration task normally exits once with code 0.
- **TLS or sign-in error.** Check trust for the certificate, keep both origins on `localhost`, and use port 5188 for the browser and 5488 for the API. Check the local password without pasting it into logs.
- **Attachment unavailable.** Check `http://127.0.0.1:9088/minio/health/ready`. Signed API traffic uses the private bucket; anonymous object access is denied. Mailpit captures optional account and invitation email locally.

For a non-demo workspace, follow the existing [.env, HTTPS and migration guide](deployment.md). Use [testing](testing.md) for a separate disposable test stack.
