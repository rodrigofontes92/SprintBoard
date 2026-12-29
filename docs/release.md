# SprintBoard 1.0.0 release guide

## Scope and readiness

The release covers authenticated project and task management, PostgreSQL persistence, the Kanban workspace, API validation and CI. See the [changelog](../CHANGELOG.md) for limitations and the [demo guide](demo.md) for the presentation script.

Before publishing, confirm the following on the release candidate.

1. Run the [local setup](../README.md#create-the-schema-and-run-the-api) against a development PostgreSQL database and apply the existing migrations.
2. Sign in, create and edit a project and tasks, move a task through the allowed states, filter the board and refresh to confirm persistence.
3. Check invalid inputs and unauthenticated access. Confirm another account cannot access the first account's projects or tasks.
4. Open the [OpenAPI document](http://localhost:5079/openapi/v1.json) while running in Development.
5. Run the CI checks and confirm the pull request and the merged commit are green.
6. Review the staged diff and run `./scripts/check-public-content.ps1`. Keep credentials, database exports, local configuration and personal paths out of the repository and release assets.

## Build a distribution

From the repository root in PowerShell, with .NET 10 and Node.js 24 installed, build the frontend before publishing the API. Use a fresh output directory for each candidate.

```powershell
Set-Location .\sprintboard-web
npm ci
npm run check
npm run build
Set-Location ..
dotnet test --project .\tests\SprintBoard.Api.Tests\SprintBoard.Api.Tests.csproj --configuration Release
dotnet publish .\SprintBoard.Api\SprintBoard.Api.csproj --configuration Release --output .\artifacts\publish
Test-Path .\artifacts\publish\wwwroot\index.html
./scripts/check-release-bundle.ps1 -Directory .\artifacts\publish
Compress-Archive -Path .\artifacts\publish\* -DestinationPath .\artifacts\SprintBoard-v1.0.0.zip
```

The path check should return `True`. The archive contains the application bundle. Inspect it before uploading and exclude secrets, local databases, logs and development configuration. The build output is ignored by Git.

## Hosting considerations

Use an HTTPS host, a secured PostgreSQL database, a secret store and persistent ASP.NET Core Data Protection keys. Apply migrations through a controlled deployment step with a backup and rollback plan. Configure trusted proxy headers when hosting behind a reverse proxy. Review monitoring, backups, email verification, account recovery and costs before enabling public registration.

The development seed and OpenAPI endpoint are disabled outside Development. No public deployment is implied by a GitHub release.

## Publish on GitHub

1. Open a pull request from `develop` to `main` after the feature changes have merged. Wait for the workflow to pass and merge the pull request.
2. Update the local `main` branch with a fast-forward pull and confirm the release commit and clean working tree.
3. Check that the tag `v1.0.0` does not already exist. Create it on the verified `main` commit and push it.
4. Create a GitHub release for `v1.0.0` with the title `SprintBoard v1.0.0 — MVP`. Use the changelog and include the demo instructions and known limits. Attach the inspected archive if useful.
5. Verify the release page, tag target and workflow result. Record the release link in the project issue after publication.
