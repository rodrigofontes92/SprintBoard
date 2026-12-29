# SprintBoard demo

This local walkthrough demonstrates the authenticated project and task workflow. It requires the [.NET 10 SDK, Node.js and PostgreSQL](../README.md#prerequisites). It creates fictional data in the configured development database.

## Prepare the environment

1. Start PostgreSQL and create the development role and database if they do not already exist. Follow the [database setup](../README.md#create-the-local-database).
2. From the repository root in PowerShell, configure the connection string as described in the [user-secrets setup](../README.md#configure-the-connection-string). Keep passwords out of source control.
3. Configure the demo password and enable the seed. Enter a local password with at least 12 characters, uppercase, lowercase, a digit and a symbol.

```powershell
Set-Location C:\Users\rodri\Projetos\SprintBoard
$demoSecret = Read-Host "Local demo password" -AsSecureString
$demoPassword = (New-Object System.Net.NetworkCredential("", $demoSecret)).Password
dotnet user-secrets set --project .\SprintBoard.Api\SprintBoard.Api.csproj "DemoSeed:Password" $demoPassword
Remove-Variable demoPassword, demoSecret
dotnet user-secrets set --project .\SprintBoard.Api\SprintBoard.Api.csproj "DemoSeed:Enabled" "true"
dotnet tool restore
dotnet ef database update --project .\SprintBoard.Api\SprintBoard.Api.csproj
dotnet run --project .\SprintBoard.Api\SprintBoard.Api.csproj --launch-profile http
```

The password is passed to the local .NET secrets tool as a process argument. Use a disposable development-only password. The seed runs only in Development and creates `demo@sprintboard.local`, two projects and three tasks in the SprintBoard demo project. Existing records are preserved. Missing sample names are recreated on startup while seeding is enabled. Changing the configured password does not reset an existing account's password.

4. Open a second PowerShell window and start the frontend.

```powershell
Set-Location C:\Users\rodri\Projetos\SprintBoard\sprintboard-web
npm ci
npm run dev
```

5. Open [http://localhost:5173](http://localhost:5173) and sign in with the demo account and the password you set. The API listens on [http://localhost:5079](http://localhost:5079).

## Three to five minute walkthrough

1. Sign in and select **SprintBoard demo**. Show the sample projects and the task board.
2. Review the To do, In progress and Done columns. Filter by priority and status, then clear the filters.
3. Create a project and add a task with a priority and due date. Move the task from To do to In progress, then Done.
4. Edit a task and refresh the browser. Confirm that the changes persist. Sign out and sign back in to show the session flow.
5. Open the [OpenAPI document](http://localhost:5079/openapi/v1.json) in Development. Explain cookie authentication, antiforgery protection and owner-scoped access. The [API guide](api.md) includes a PowerShell example.

## Stop and reset

Press Ctrl+C in both terminals. Disable automatic seeding when finished.

```powershell
Set-Location C:\Users\rodri\Projetos\SprintBoard
dotnet user-secrets set --project .\SprintBoard.Api\SprintBoard.Api.csproj "DemoSeed:Enabled" "false"
dotnet user-secrets remove --project .\SprintBoard.Api\SprintBoard.Api.csproj "DemoSeed:Password"
```

Disabling the seed leaves the demo records in PostgreSQL. Remove the fictional account through an approved local database procedure if cleanup is needed. Deleting its projects also deletes their tasks. Back up any data you want to keep first.

## Deployment scope

This walkthrough runs locally. A public deployment requires an HTTPS hosting environment, a managed or secured PostgreSQL instance, a secret store, persistent ASP.NET Core data protection keys and a migration plan. Build the [same-origin bundle](../README.md#build-the-same-origin-deployment-bundle) for deployment. Development seeding and the OpenAPI endpoint are disabled outside Development. Review account recovery, email verification, monitoring, backups and hosting costs before offering the service publicly.
