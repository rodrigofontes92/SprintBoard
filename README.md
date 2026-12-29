# SprintBoard

SprintBoard is a small project and task management application for small teams. The MVP combines a same-origin ASP.NET Core API and React/TypeScript single-page application with PostgreSQL persistence and cookie-based authentication.

## Stack

- .NET 10 and ASP.NET Core Web API with controllers
- Entity Framework Core 10 with Npgsql and PostgreSQL 18
- ASP.NET Core Identity with an HTTP-only browser session cookie
- React 19, TypeScript 6, and Vite 8
- Node.js 24 LTS for frontend tooling

Architecture decisions are recorded in [`docs/adr`](docs/adr/).

## Documentation and demo

- [API guide](docs/api.md) covers routes, authentication, validation and a PowerShell walkthrough.
- [Demo guide](docs/demo.md) includes setup, sample data, a short presentation walkthrough and deployment considerations.
- [Release guide](docs/release.md) covers final verification, packaging and publication.
- [Changelog](CHANGELOG.md) records the release scope.
- The generated OpenAPI document is available at `/openapi/v1.json` in Development.

## Prerequisites

- .NET 10 SDK
- Node.js 24.14.1+ (recommended) or Node.js 22.12+ in the 22.x line and its bundled npm
- PostgreSQL 18 running on the local machine
- Git

## Create the local database

Connect to the local PostgreSQL server as an administrator and run:

```sql
CREATE ROLE app_user LOGIN;
CREATE DATABASE app_database OWNER app_user;
```

Then set a strong password for `app_user` in `psql`:

```text
\password app_user
```

The application role owns only the development database. Do not use it as a PostgreSQL administrator.

## Configure the connection string

From the repository root, store the local connection string with .NET user secrets. Use the role, database and password created for your environment. The names below are examples:

```powershell
$secret = Read-Host "Database password" -AsSecureString
$password = (New-Object System.Net.NetworkCredential("", $secret)).Password
$connection = New-Object System.Data.Common.DbConnectionStringBuilder
$connection["Host"] = "localhost"
$connection["Port"] = 5432
$connection["Database"] = "app_database"
$connection["Username"] = "app_user"
$connection["Password"] = $password
dotnet user-secrets set --project .\SprintBoard.Api\SprintBoard.Api.csproj "ConnectionStrings:DefaultConnection" $connection.ConnectionString
Remove-Variable secret, password, connection
```

User secrets are stored outside this repository and must never be committed. The secrets tool receives the value as a local process argument. Production credentials belong in the hosting provider's secret store.

## Create the schema and run the API

From the repository root:

```powershell
dotnet tool restore
dotnet ef database update --project .\SprintBoard.Api\SprintBoard.Api.csproj
dotnet run --project .\SprintBoard.Api\SprintBoard.Api.csproj --launch-profile http
```

The API listens on `http://localhost:5079`. Its OpenAPI document is available at `/openapi/v1.json` in Development.

Development over local HTTP uses host cookies without the `__Host-` prefix and only sets the `Secure` attribute for HTTPS requests. Outside Development, both authentication and antiforgery cookies use the `__Host-` prefix and always require HTTPS.

### Project task API

Tasks are accessed through their parent project. All routes require an authenticated session, and `POST`, `PUT`, and `DELETE` requests require the antiforgery token in `X-CSRF-TOKEN`.

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/api/projects/{projectId}/tasks` | List tasks in an owned project |
| `GET` | `/api/projects/{projectId}/tasks/{taskId}` | Read one task |
| `POST` | `/api/projects/{projectId}/tasks` | Create a task in an owned project |
| `PUT` | `/api/projects/{projectId}/tasks/{taskId}` | Edit a task and request a status transition |
| `DELETE` | `/api/projects/{projectId}/tasks/{taskId}` | Delete a task |

Task statuses are returned as strings: `todo`, `inProgress`, or `done`. Tasks start as `todo`; allowed transitions are `todo` to `inProgress`, `inProgress` to `todo` or `done`, and `done` back to `inProgress`. Priorities are `low`, `medium`, and `high`. Task access is always checked against the owning project.

API errors use `application/problem+json`. Validation responses include an `errors` object; authentication, authorization, missing resources, conflicts, and invalid status transitions include a safe title and detail. An unexpected server error returns a generic message and a trace ID; diagnostic details are written to server logs and are not sent to clients. A missing or inaccessible project/task uses the same response so the API does not reveal another user's resources.

The repository includes the initial migration, the project update migration, and the project task migration. Apply them with `dotnet ef database update`; do not create another `InitialCreate` migration.

### Optional development demo data

Demo seeding is disabled by default and runs only in the Development environment. To create the fictional `demo@sprintboard.local` account, two sample projects and three tasks in the SprintBoard demo project, set a development-only password in user-secrets and enable the seed:

```powershell
$secret = Read-Host "Local demo password" -AsSecureString
$password = (New-Object System.Net.NetworkCredential("", $secret)).Password
dotnet user-secrets set --project .\SprintBoard.Api\SprintBoard.Api.csproj "DemoSeed:Password" $password
Remove-Variable secret, password
dotnet user-secrets set --project .\SprintBoard.Api\SprintBoard.Api.csproj "DemoSeed:Enabled" "true"
```

After applying migrations, start the API once. Seeding creates missing sample records by name and preserves existing records. It does not reset an existing account's password. Disable the seed after the demo to prevent deleted sample records from being recreated. Do not put the demo password in source control or use the demo account in a deployed environment. See the [demo guide](docs/demo.md) for the full walkthrough.

## Run the React application

Open a second terminal at the repository root and run:

```powershell
Set-Location .\sprintboard-web
npm ci
npm run dev
```

Vite serves the UI at `http://localhost:5173` and forwards `/api` requests to the local API. Node 24 LTS is the project baseline; Node 22.12+ also meets Vite's minimum version.

## Build the same-origin deployment bundle

Build the static frontend into the API's `wwwroot` directory, then publish the API:

```powershell
Set-Location .\sprintboard-web
npm ci
npm run build
Set-Location ..
dotnet publish .\SprintBoard.Api\SprintBoard.Api.csproj --configuration Release
```

Outside Development, ASP.NET Core serves the React files from the same origin as the API. Configure HTTPS and the connection string in the hosting environment before deployment.

## Run the API tests

```powershell
dotnet test --project .\tests\SprintBoard.Api.Tests\SprintBoard.Api.Tests.csproj --configuration Release
```

The API integration tests use a temporary SQLite database. Local development and deployment use PostgreSQL.

GitHub Actions runs the frontend check and build, the .NET Release build, and the API tests on pushes and pull requests targeting `develop` or `main`. After the workflow reaches the default branch, it can also be started manually from the Actions tab.

The workflow also runs `./scripts/check-public-content.ps1` with PowerShell to flag common private paths, credentials, private workspace links and non-example email addresses. Review the staged diff before publishing. The check is a safeguard and cannot detect every kind of private data.

## Current scope

- Users can register, sign in, sign out, and inspect their session.
- Each authenticated user can create, list, read, edit, and delete only their own projects.
- Users can manage project tasks on a Kanban board with status and priority filters.
- State-changing browser requests use an antiforgery token.
- Project sharing, email confirmation, hosting, and production account recovery are later project work. The board uses explicit status controls; drag-and-drop and pagination are outside the current scope.
