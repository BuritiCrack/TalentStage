# TalentStage

TalentStage is a full-stack logistics event management application built with **ASP.NET Core** and **Blazor WebAssembly**. It supports event applications, role-based administration, workgroup assignments, coordinator tools, and per-group capacity limits.

[Features](#features) · [Local setup](#local-setup) · [Workgroup rules](#workgroup-rules) · [Tests](#tests) · [Documentation](#documentation)

## Features

### Participants

- Register, confirm an email address, sign in, and recover or change a password.
- Update a profile and upload a profile image.
- Browse events, submit applications with comments, track application status, and cancel personal applications.
- View a personal team from an event application: event name, group name, and coordinator name. This view does not expose the member list and remains available after the event ends.

### Administrators

- Manage users, events, event applications, states, and cities.
- Create and edit workgroups, select coordinators, and configure group capacity.
- See accepted, assigned, and unassigned participant totals for an event, and inspect accepted people without a group.
- Manage eligible members individually or in batches, subject to the same capacity and event-end restrictions as other authorized actors.

### Coordinators

- Access their assigned groups through the coordinator-only personal groups navigation.
- Manage members of their own assigned groups, but not other coordinators' groups.
- Use the same eligibility, exclusivity, capacity, and event-end rules enforced by the backend.

## Technology and structure

| Area | Implementation |
| --- | --- |
| Runtime | .NET 8 / ASP.NET Core 8 |
| Frontend | Blazor WebAssembly, Bootstrap, SweetAlert2, Blazored.Modal |
| Persistence | SQL Server; Entity Framework Core 9.0.6 |
| Authentication | ASP.NET Core Identity and JWT bearer tokens |
| Images | Local disk in Development; Azure Blob Storage in other environments |
| Email | MailKit with SMTP configuration |
| API documentation | Swagger/OpenAPI, available in Development |
| Tests | MSTest, HTTP integration tests, and rendered UI tests |

Paths below are relative to the repository root:

```text
Logistico_WebAPI/
├── Logistico_WebAPI.sln
├── LogisticoWebAPI.Backend/       # Controllers, repositories, units of work, EF context and migrations
├── LogisticoWebAPI.Frontend/      # Razor pages, authentication provider and HTTP repositories
├── LogisticoWebAPI.Shared/        # Shared entities, DTOs, enums and responses
├── LogisticoWebAPI.Test/          # Automated regression tests
└── Docs/                         # Workgroup, branching and CI documentation
.github/
├── scripts/                      # CI validation and artifact tooling
└── workflows/ci-cd.yml            # Validation, build/test and artifact pipeline
```

The backend uses dependency injection, repository and unit-of-work abstractions, and shared DTOs. `LogisticoWebAPI.Shared` is a library dependency, not a separate service to start.

## Local setup

### 1. Prerequisites and clone

- A .NET SDK capable of building the `net8.0` projects, with the .NET 8 runtime available.
- SQL Server, or SQL Server LocalDB for a compatible Windows development setup.
- Git and, optionally, Visual Studio 2022 or another .NET-capable editor.
- SMTP configuration for account confirmation and recovery workflows.
- An Entity Framework CLI compatible with the project's **EF Core 9.0.6** packages if applying migrations from the command line.

Azure Storage is not required for image uploads in Development.

```bash
git clone https://github.com/BuritiCrack/TalentStage.git
cd TalentStage
dotnet restore Logistico_WebAPI/Logistico_WebAPI.sln
```

### 2. Configure the backend

Keep local configuration in the backend's development settings or an appropriate secret/environment configuration source. Never commit real connection credentials, SMTP passwords, storage keys, or JWT signing keys.

The actual database configuration key is **`ConnectionStrings:LogisticoDatabase`**, not `DefaultConnection`.

| Setting | Explicit environment override | Purpose |
| --- | --- | --- |
| `ConnectionStrings:LogisticoDatabase` | `LOGISTICO_DATABASE_CONNECTION` | SQL Server connection |
| `jwtKey` | `JWT_SECRET_KEY` | JWT signing key |
| `Mail:Password` | `MAIL_SECRET` | SMTP password |
| `ConnectionStrings:AzureStorage` | `AZURE_STORAGE_CONNECTION` | Azure images outside Development |

The explicit environment overrides above take precedence over their corresponding configuration entries. The normal ASP.NET Core configuration chain also applies to the fallback entries.

Example configuration **shape only**; replace the placeholders locally:

```json
{
  "ConnectionStrings": {
    "LogisticoDatabase": "Server=localhost;Database=LogisticoDB;Trusted_Connection=True;TrustServerCertificate=True;"
  },
  "jwtKey": "<provide-a-long-random-local-signing-key>",
  "Mail": {
    "From": "<sender-email>",
    "Name": "TalentStage",
    "Smtp": "<smtp-host>",
    "Port": 587,
    "Password": "<smtp-secret>"
  },
  "Url Frontend": "localhost:7241"
}
```

The backend requires the database connection, JWT key, and mail-password setting at startup. Email delivery also needs valid sender and SMTP settings; do not assume account confirmation works without a mail service. For Gmail, use an application password where required, not your regular account password.

For Windows LocalDB, a connection can use `Server=(localdb)\\MSSQLLocalDB` with Windows authentication. Confirm the intended server and database before running any migration.

### 3. Prepare the database

**Back up an existing database before changing its schema.** Review pending migrations and the configured target; do not point development tooling at a production database accidentally.

From the repository root, with compatible EF tooling available:

```bash
dotnet ef migrations list --project Logistico_WebAPI/LogisticoWebAPI.Backend --startup-project Logistico_WebAPI/LogisticoWebAPI.Backend
dotnet ef database update --project Logistico_WebAPI/LogisticoWebAPI.Backend --startup-project Logistico_WebAPI/LogisticoWebAPI.Backend
```

`database update` applies pending migrations, not just the most recent one. The backend startup code invokes `SeedDb`; do not treat startup-project tooling as guaranteed side-effect-free. Review that initialization path before using it against existing data.

For workgroup capacity, **`20260720000000_AddWorkGroupCapacity` must be applied before running the new workgroup queries**. It adds `WorkGroups.Capacity` as a nullable integer with no default or backfill. If the code runs against an older schema, SQL Server returns `Invalid column name 'Capacity'`.

Migrations update the schema. Application startup separately invokes the seed routine; applying migrations is not the same as seeding users or geographic data. Review `LogisticoWebAPI.Backend/Data/SeedDb.cs` before the first launch, and secure any seeded accounts. Do not rely on development seed accounts for a public deployment.

### 4. Run both applications

Use the HTTPS launch profiles so the frontend matches its currently configured API address:

```bash
# Terminal 1, from the repository root
dotnet run --project Logistico_WebAPI/LogisticoWebAPI.Backend --launch-profile https
```

```bash
# Terminal 2, from the repository root
dotnet run --project Logistico_WebAPI/LogisticoWebAPI.Frontend --launch-profile https
```

| Service | Development address |
| --- | --- |
| Backend | `https://localhost:7172` |
| Swagger | `https://localhost:7172/swagger` |
| Frontend | `https://localhost:7241` |

The frontend currently sets its API base address directly in `LogisticoWebAPI.Frontend/Program.cs` to `https://localhost:7172/`. Adjust it if the backend address changes; changing a launch profile alone does not update that client address. Set up and trust a local HTTPS development certificate if your environment requires one.

In Visual Studio, configure **both Backend and Frontend** as startup projects. Shared builds as a dependency and should not be configured as a separate startup service.

## Workgroup rules

| Rule | Current behavior |
| --- | --- |
| Administrative configuration | Only persisted Admin/SuperAdmin users may create groups or configure their capacity. A claimed role alone does not bypass the server checks. |
| Coordinator permissions | An assigned coordinator manages members only within their own group. Administrative group configuration is separate. |
| Eligibility | Participants must meet the backend's event application and membership requirements. |
| Exclusivity | A person cannot be assigned to multiple workgroups for the same event. |
| Counting | Only members consume capacity; the coordinator does not consume a place. |
| New groups | Require a positive integer capacity. Capacity belongs to the group, not the event. |
| Existing groups | Remain unconfigured (`NULL`) until an administrator sets a limit; no default capacity is invented. |
| Capacity edits | A limit cannot be reduced below current membership. Omitting or sending `null` does not clear an already configured limit. |
| Full groups | Further additions are rejected for everyone, including administrators. Removing members remains a separate operation. |
| Batches and concurrency | Batch additions are atomic. SQL Server group-row locking coordinates additions and capacity edits to prevent overfilling under concurrent requests. |
| Ended events | Additions and removals are blocked at or after the event end time, interpreted as Colombian wall time (UTC-5). Read-only views remain available. |

The interface displays occupancy, configured capacity, and remaining places or an unconfigured-capacity state. Full groups do not bypass server validation even when a request is sent outside the UI.

See the [member rules](Logistico_WebAPI/Docs/workgroup-members.md), [administration guide](Logistico_WebAPI/Docs/workgroup-administration.md), and [design notes](Logistico_WebAPI/Docs/workgroup-design.md) for detailed routes and response behavior. Documentation is maintained in English; original-language quotations and observable API/UI messages are preserved as literal evidence.

## Images and storage

### Development: local files

`LocalFileStorage` stores uploaded bytes under:

```text
Logistico_WebAPI/LogisticoWebAPI.Backend/wwwroot/uploads/{container}/{generated-name}.jpg
```

PNG files are also supported. Directories are created as needed; runtime uploads are excluded from Git.

- Images are served **publicly, without authentication**, from the backend's `/uploads/...` path. Do not put private documents there.
- Returned absolute URLs use the current request's scheme, host, port, and path base. Use a backend address the browser can reach; configure proxy forwarding appropriately when relevant.
- Only `.jpg` and `.png` extensions are accepted. The storage implementation does not validate or convert the image bytes. Container names must be simple lowercase names, not paths.
- Replacing a local image deletes the old local file and writes a new one. Deleting a missing file is idempotent; URLs from other origins are not deleted by the local implementation.
- Switching environments does not migrate images or rewrite stored URLs. Existing Azure images still depend on their original Azure URLs.
- Back up uploaded files together with the data that references them. Ephemeral disks and deleting `uploads` can lose images. Do not allow other processes to create symbolic links or concurrently modify the storage tree.

### Other environments: Azure Blob Storage

All environments other than Development select Azure-backed `FileStorage`, requiring `AZURE_STORAGE_CONNECTION` or `ConnectionStrings:AzureStorage`. Supply the connection securely; do not commit storage account keys.

## API and authentication

Swagger lists the available controllers, request models, and responses in Development. Use it as the executable API reference rather than relying on a static endpoint inventory.

The API covers accounts, events, event applications, states, cities, and workgroups, including administrative summaries, assignments, and member-management operations.

1. Sign in through the accounts API to obtain a JWT.
2. In Swagger, select **Authorize** and enter `Bearer <token>`.
3. Call the endpoints permitted for the authenticated account.

Roles are `SuperAdmin`, `Admin`, `Coordinator`, and `User`; permissions are endpoint-specific. The backend uses Identity password hashing, confirmed-email sign-in, token validation, and persisted-user checks for sensitive workgroup operations.

The current configuration is **not a production-hardening guarantee**: JWT issuer/audience validation is disabled, CORS currently accepts arbitrary origins with credentials, and the password policy is permissive. Review these settings, secret management, seed behavior, storage exposure, and error responses before exposing a deployment publicly. Never share bearer tokens or complete exception dumps containing request headers.

## Tests

Run these commands from the repository root:

```bash
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj
```

For a focused workgroup run:

```bash
dotnet test Logistico_WebAPI/LogisticoWebAPI.Test/LogisticoWebAPI.Test.csproj --filter "FullyQualifiedName~WorkGroup"
```

To match the Release build/analyzer settings used by CI:

```bash
dotnet build Logistico_WebAPI/Logistico_WebAPI.sln -c Release -p:EnableNETAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:AnalysisLevel=8.0 -p:CodeAnalysisTreatWarningsAsErrors=true
dotnet test Logistico_WebAPI/Logistico_WebAPI.sln --no-build --no-restore -c Release
```

Coverage includes HTTP authorization, event assignment exclusivity, capacity boundaries, batch atomicity, rendered member-management and capacity forms, event-end restrictions, and migration metadata. InMemory tests validate business rules but **do not prove SQL Server locking or transaction behavior**; concurrency verification requires a separate isolated SQL Server database.

## CI and delivery

The GitHub Actions workflow validates branch names and Conventional Commit-style PR titles, then builds with analyzers and runs tests. A successful push to `main` also packages backend/frontend outputs into a SHA-addressed artifact with a file manifest and receipt checks.

Tag-triggered deployment is explicitly blocked until hosting is selected. A green build is not evidence of a production deployment or that a database migration has run in another environment.

See [CI artifacts](Logistico_WebAPI/Docs/ci-artifacts.md) and [branching strategy](Logistico_WebAPI/Docs/branching-strategy.md). Use branches such as `feat/event-tools`, `fix/member-validation`, or `docs/readme-english`, keep tests and documentation with their behavior changes, and open a pull request. After a squash merge, start new work from updated `main` instead of reusing the old feature branch.

## Documentation

- [Workgroup administration](Logistico_WebAPI/Docs/workgroup-administration.md)
- [Workgroup members and capacity](Logistico_WebAPI/Docs/workgroup-members.md)
- [Workgroup design](Logistico_WebAPI/Docs/workgroup-design.md)
- [Workgroup deletion](Logistico_WebAPI/Docs/workgroup-deletion.md)
- [Branching strategy](Logistico_WebAPI/Docs/branching-strategy.md)
- [CI artifact contract](Logistico_WebAPI/Docs/ci-artifacts.md)

Source and collaboration: [BuritiCrack/TalentStage](https://github.com/BuritiCrack/TalentStage) · [Issues](https://github.com/BuritiCrack/TalentStage/issues)
