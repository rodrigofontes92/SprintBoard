# Changelog

## 1.0.0

### Added

- Account registration, sign-in and sign-out with cookie-based authentication.
- Owner-scoped project and task APIs with PostgreSQL persistence and EF Core migrations.
- React project workspace, task forms, Kanban columns and status and priority filters.
- Task transition validation, antiforgery protection and consistent API problem responses.
- GitHub Actions build and test workflow, OpenAPI documentation and development-only demo data.
- Local setup, API walkthrough, demo script and release checklist.

### Security and operations

- Production cookies require HTTPS. Deployment requires a protected connection string and persistent Data Protection keys.
- Public registration still needs an email verification and account recovery strategy before production use.
- Automated API tests use SQLite. Validate PostgreSQL migrations and the browser workflow in the target environment.

### Known limits

- Projects are owned by one user. Sharing, drag-and-drop, pagination and external integrations are outside the MVP.
- No public hosting service is configured. The local demo uses fictional data.
