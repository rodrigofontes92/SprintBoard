# SprintBoard API

The API uses JSON over HTTP in local development and HTTPS in deployed environments. Start it using the [local setup](../README.md#create-the-schema-and-run-the-api). In Development, the machine-readable OpenAPI document is available at [http://localhost:5079/openapi/v1.json](http://localhost:5079/openapi/v1.json). The endpoint is not exposed outside Development.

## Authentication and request protection

The browser uses an HTTP-only session cookie. Registering also signs the user in. For every state-changing request, first call `GET /api/auth/antiforgery`, retain its cookies and send the returned `requestToken` in the `X-CSRF-TOKEN` header. Fetch a fresh token after signing in, registering or signing out because tokens are tied to the current identity. Use the same cookie jar for all requests. The Vite development server proxies `/api` to the API.

Session and antiforgery cookies can be used over local HTTP in Development. Outside Development they have the `__Host-` prefix and require HTTPS. Keep production credentials and data protection keys in the hosting environment.

| Method | Route | Request body | Success |
| --- | --- | --- | --- |
| GET | `/api/auth/antiforgery` | None | 200, request token and cookie |
| POST | `/api/auth/register` | `email`, `password` | 201, user and session cookie |
| POST | `/api/auth/login` | `email`, `password` | 200, user and session cookie |
| POST | `/api/auth/logout` | None | 204 |
| GET | `/api/auth/me` | None | 200, current user |

Passwords must contain at least 12 characters, including uppercase, lowercase, a digit and a non-alphanumeric character. The user response contains `id` and `email`. Failed sign-in returns 401 with a generic message.

## Projects

All project and task routes require a signed-in user. The API only returns resources owned by that user. Missing and inaccessible resources both return 404. Project names are unique per owner.

| Method | Route | Request body | Success |
| --- | --- | --- | --- |
| GET | `/api/projects` | None | 200, project array |
| GET | `/api/projects/{id}` | None | 200, project |
| POST | `/api/projects` | `name`, optional `description` | 201, project |
| PUT | `/api/projects/{id}` | `name`, optional `description` | 200, project |
| DELETE | `/api/projects/{id}` | None | 204 |

Project responses contain `id`, `name`, `description`, `createdAt` and `updatedAt`. Names are limited to 120 characters and descriptions to 2,000. Deleting a project also deletes its tasks.

## Tasks

| Method | Route | Request body | Success |
| --- | --- | --- | --- |
| GET | `/api/projects/{projectId}/tasks` | None | 200, task array |
| GET | `/api/projects/{projectId}/tasks/{taskId}` | None | 200, task |
| POST | `/api/projects/{projectId}/tasks` | `title`, `description`, `priority`, `dueDate` | 201, task |
| PUT | `/api/projects/{projectId}/tasks/{taskId}` | `title`, `description`, `status`, `priority`, `dueDate` | 200, task |
| DELETE | `/api/projects/{projectId}/tasks/{taskId}` | None | 204 |

Task responses contain `id`, `projectId`, `title`, `description`, `status`, `priority`, `dueDate`, `createdAt` and `updatedAt`. Titles are limited to 160 characters and descriptions to 2,000. Description and due date may be null. Dates use `YYYY-MM-DD`. Priorities are `low`, `medium` and `high`.

New tasks start in `todo`. Allowed transitions are `todo` to `inProgress`, `inProgress` to `todo` or `done`, and `done` to `inProgress`. Keeping the current status is allowed. A direct transition from `todo` to `done` returns 400.

## Errors

Errors use `application/problem+json` where applicable. Validation errors include an `errors` object. Common statuses are 400 for invalid input or antiforgery validation, 401 for unauthenticated requests, 404 for inaccessible or missing resources, and 409 for a duplicate project name. Unexpected errors return a generic message and a trace ID for correlation with server logs.

## PowerShell example

With the API running, this example signs in to the [development demo account](demo.md), creates a project and a task, moves it to In Progress and reads it back. It creates persistent records in the configured database. Enter the demo password when prompted.

```powershell
$base = "http://localhost:5079"
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$token = Invoke-RestMethod -Uri "$base/api/auth/antiforgery" -WebSession $session
$secret = Read-Host "Demo password" -AsSecureString
$password = (New-Object System.Net.NetworkCredential("", $secret)).Password
$login = @{ email = "demo@sprintboard.local"; password = $password } | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri "$base/api/auth/login" -WebSession $session `
    -Headers @{ "X-CSRF-TOKEN" = $token.requestToken } -ContentType "application/json" -Body $login
Remove-Variable password, secret, login
$token = Invoke-RestMethod -Uri "$base/api/auth/antiforgery" -WebSession $session
$headers = @{ "X-CSRF-TOKEN" = $token.requestToken }
$projectBody = @{ name = "API demo $(Get-Date -Format yyyyMMddHHmmss)"; description = "Walkthrough" } | ConvertTo-Json
$project = Invoke-RestMethod -Method Post -Uri "$base/api/projects" -WebSession $session `
    -Headers $headers -ContentType "application/json" -Body $projectBody
$taskBody = @{ title = "Review the demo"; priority = "high"; description = $null; dueDate = $null } | ConvertTo-Json
$task = Invoke-RestMethod -Method Post -Uri "$base/api/projects/$($project.id)/tasks" -WebSession $session `
    -Headers $headers -ContentType "application/json" -Body $taskBody
$updateBody = @{ title = $task.title; priority = "high"; status = "inProgress"; description = $null; dueDate = $null } | ConvertTo-Json
Invoke-RestMethod -Method Put -Uri "$base/api/projects/$($project.id)/tasks/$($task.id)" -WebSession $session `
    -Headers $headers -ContentType "application/json" -Body $updateBody
Invoke-RestMethod -Uri "$base/api/projects/$($project.id)/tasks/$($task.id)" -WebSession $session
```
