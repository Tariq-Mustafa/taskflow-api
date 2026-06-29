# TaskFlow API

A REST API for a task management app, built with **ASP.NET Core 8** and **Entity Framework Core**. Supports JWT-based user authentication, full CRUD on tasks, recurring tasks, soft delete with restore, search/sort/filter, **FluentValidation** request validation, and in-app notifications powered by **Hangfire** background jobs. Covered by both unit and integration tests.

## Features

- 🔐 User registration & login with JWT bearer authentication
- ✅ Full CRUD for tasks (create, read, update, delete)
- 🧰 **FluentValidation** on every write endpoint and on list query parameters — clear, structured 400 responses with one error message per invalid field, including cross-field rules (e.g. `dueAfter` must be on or before `dueBefore`) that Data Annotations can't express
- 🗑️ **Soft delete with restore** — deleted tasks go to a "trash" instead of disappearing forever, and can be restored or permanently purged
- 🔁 **Recurring tasks** — set a task to repeat every N days; completing it automatically creates the next occurrence
- 🔔 **In-app notifications**, generated two ways:
  - Immediately, when completing a recurring task creates its next occurrence
  - On a schedule, via a **Hangfire** background job that scans for tasks due soon or overdue
- 🔎 **Search and filtering** — free-text search over title/description, filter by status, priority, or due date range
- ↕️ **Sorting** — by creation date, due date, priority, or title, ascending or descending
- 📄 Paginated list endpoints
- 🔒 Tasks (and notifications) are scoped per user — you can only see and modify your own
- 🧪 **Unit tests** for controllers and services (xUnit, FluentAssertions, EF Core InMemory)
- 🧪 **Integration tests** that exercise the real HTTP pipeline end-to-end via `WebApplicationFactory`
- 📘 Swagger / OpenAPI docs with a built-in "Authorize" button for testing JWT-protected endpoints
- 📊 Hangfire Dashboard at `/hangfire` to inspect and manually trigger background jobs

## Tech stack

| Layer            | Technology                                    |
|-------------------|------------------------------------------------|
| Framework        | ASP.NET Core 8 (Web API, Controllers)          |
| ORM              | Entity Framework Core 8                        |
| Database         | SQL Server (LocalDB for local development)     |
| Auth             | JWT Bearer tokens, BCrypt password hashing      |
| Validation       | FluentValidation (manual validation, called explicitly in each controller action) |
| Background jobs  | Hangfire (SQL Server storage in dev/prod, in-memory storage in tests) |
| Unit tests       | xUnit, FluentAssertions, EF Core InMemory       |
| Integration tests | xUnit, FluentAssertions, `WebApplicationFactory`, EF Core InMemory |
| API docs         | Swashbuckle (Swagger UI)                        |

## Project structure

```
TaskFlow/
├── src/
│   └── TaskFlow.Api/
│       ├── Controllers/      # AuthController, TasksController, NotificationsController
│       ├── Data/              # DbContext (with soft-delete query filter) + design-time factory
│       ├── Dtos/               # Request/response models (kept separate from entities)
│       ├── Helpers/             # ClaimsPrincipal extension + manual FluentValidation helper
│       ├── Models/               # User, TaskItem, Notification entities
│       ├── Services/              # JWT token generation, Hangfire reminder job
│       ├── Validators/             # FluentValidation rules for every write endpoint + query params
│       └── Program.cs
└── tests/
    ├── TaskFlow.Tests/                    # Unit tests (call controllers directly)
    │   ├── Controllers/
    │   ├── Services/
    │   └── Helpers/
    └── TaskFlow.IntegrationTests/         # Integration tests (real HTTP, via WebApplicationFactory)
        ├── AuthEndpointsTests.cs
        ├── TaskEndpointsTests.cs
        ├── NotificationEndpointsTests.cs
        ├── TaskFlowApiFactory.cs           # Swaps SQL Server → EF Core InMemory for tests
        └── IntegrationTestBase.cs
```

## Getting started

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server LocalDB (comes with Visual Studio) **or** any SQL Server instance — or swap the
  EF Core provider for SQLite/PostgreSQL if you'd rather not use SQL Server

### 1. Clone and restore

```bash
git clone <your-repo-url>
cd TaskFlow
dotnet restore
```

### 2. Set your JWT secret

Don't commit a real secret to `appsettings.json`. Use the .NET Secret Manager instead:

```bash
cd src/TaskFlow.Api
dotnet user-secrets set "Jwt:Key" "a-long-random-string-at-least-32-characters"
```

### 3. Apply migrations

```bash
dotnet tool install --global dotnet-ef   # one-time, if you don't have it
cd src/TaskFlow.Api
dotnet ef migrations add CreateDatabase
dotnet ef database update
```

### 4. Run the API

```bash
dotnet run --project src/TaskFlow.Api
```

Swagger UI opens automatically at `https://localhost:7080/swagger` (or check the console output for the exact port). The Hangfire Dashboard is available at `https://localhost:7080/hangfire`.

### 5. Run the tests

```bash
dotnet test
```

This runs both the unit tests (`TaskFlow.Tests`) and the integration tests (`TaskFlow.IntegrationTests`). Integration tests spin up the real app in-memory — no SQL Server connection needed for `dotnet test` to pass.

## API overview

### Auth

| Method | Endpoint                | Auth required | Description               |
|--------|---------------------------|----------------|------------------------------|
| POST   | `/api/auth/register`      | No             | Create a new account        |
| POST   | `/api/auth/login`          | No             | Log in and receive a JWT    |

### Tasks

| Method | Endpoint                       | Auth required | Description                                 |
|--------|----------------------------------|----------------|------------------------------------------------|
| GET    | `/api/tasks`                     | Yes            | List your tasks — paginated, searchable, filterable, sortable |
| GET    | `/api/tasks/{id}`                 | Yes            | Get a single task by id                       |
| POST   | `/api/tasks`                       | Yes            | Create a new task (optionally recurring)      |
| PUT    | `/api/tasks/{id}`                   | Yes            | Replace a task's details                      |
| PATCH  | `/api/tasks/{id}/status`              | Yes            | Update only a task's status                   |
| DELETE | `/api/tasks/{id}`                     | Yes            | **Soft-delete** a task (moves it to trash)     |
| GET    | `/api/tasks/deleted`                   | Yes            | List your soft-deleted tasks (the "trash")     |
| POST   | `/api/tasks/{id}/restore`               | Yes            | Restore a soft-deleted task                    |
| DELETE | `/api/tasks/{id}/permanent`              | Yes            | Permanently delete a task (must be trashed first) |

#### Query parameters for `GET /api/tasks`

| Parameter    | Type     | Description                                              |
|--------------|----------|------------------------------------------------------------|
| `pageNumber` | int      | Default `1`, must be 1 or greater                            |
| `pageSize`   | int      | Default `10`, must be between 1 and 50 (rejected with 400 otherwise) |
| `status`     | enum     | `Pending`, `InProgress`, or `Completed`                       |
| `priority`   | enum     | `Low`, `Medium`, or `High`                                     |
| `search`     | string   | Case-insensitive partial match against title and description    |
| `dueAfter`   | datetime | Only tasks due on or after this date                              |
| `dueBefore`  | datetime | Only tasks due on or before this date                               |
| `sortBy`     | enum     | `CreatedAt` (default), `DueDate`, `Priority`, or `Title`               |
| `descending` | bool     | Default `true`                                                           |

### Notifications

| Method | Endpoint                         | Auth required | Description                          |
|--------|-------------------------------------|----------------|------------------------------------------|
| GET    | `/api/notifications`                 | Yes            | List your notifications (`?unreadOnly=true` to filter) |
| PATCH  | `/api/notifications/{id}/read`         | Yes            | Mark one notification as read              |
| PATCH  | `/api/notifications/read-all`            | Yes            | Mark all of your notifications as read       |

## Validation

Every write endpoint (`POST`/`PUT` on auth and tasks) and the `GET /api/tasks` query parameters are validated with **FluentValidation**, called manually at the top of each controller action. Invalid requests get a `400 Bad Request` with one message per invalid field, shaped like ASP.NET Core's standard validation problem response:

```json
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "Title": ["Title is required."],
    "RecurrenceIntervalDays": ["Recurrence interval must be between 1 and 365 days."]
  }
}
```

### Auth rules

| Field | Rules |
|---|---|
| `username` (register) | Required, 3–50 characters, letters/numbers/underscores only |
| `email` (register) | Required, valid email format, max 256 characters |
| `password` (register) | Required, 8–100 characters, must contain an uppercase letter, a lowercase letter, and a digit |
| `username` / `password` (login) | Required (no complexity rules — login only checks the password is *correct*, not that it's *strong*) |

### Task rules

| Field | Rules |
|---|---|
| `title` | Required, max 200 characters |
| `description` | Max 2000 characters |
| `priority` / `status` | Must be a valid enum value |
| `dueDate` (create only) | Cannot be in the past. Not enforced on update, since updating is also how a task gets marked `Completed` — and an overdue task's original due date is, by definition, already in the past |
| `recurrenceIntervalDays` | When provided, must be between 1 and 365 |

### `GET /api/tasks` query parameter rules

| Field | Rules |
|---|---|
| `pageNumber` | Must be 1 or greater |
| `pageSize` | Must be between 1 and 50 |
| `search` | Max 200 characters |
| `dueAfter` / `dueBefore` | `dueAfter` must be on or before `dueBefore` (a cross-field rule — the kind of check Data Annotations can't express, which is the main reason this project uses FluentValidation instead of relying on Data Annotations alone) |

### Why both Data Annotations and FluentValidation?

The DTOs still carry `[Required]`/`[StringLength]` attributes from before FluentValidation was added. They're harmless redundancy at this point — `[ApiController]` triggers them automatically and would return its own 400 first in some cases, before a FluentValidation rule even runs. They're kept as a defensive second layer, but FluentValidation is what actually defines the rules that matter (complexity rules, regexes, cross-field checks) since Data Annotations can't express most of them anyway.

## Recurring tasks

Set `recurrenceIntervalDays` when creating a task:

```bash
curl -X POST https://localhost:7080/api/tasks \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer YOUR_TOKEN" \
  -d '{"title":"Water the plants","recurrenceIntervalDays":7}'
```

When you mark that task `Completed` (via `PUT` or `PATCH .../status`), the API automatically:

1. Creates the next occurrence, due `recurrenceIntervalDays` after the original due date (`Pending` status, linked via `parentTaskId`)
2. Creates an in-app notification letting you know the next occurrence was scheduled

## Due-date reminders (Hangfire)

A recurring Hangfire job (`task-due-date-reminders`) runs every 15 minutes and scans for tasks that are:

- Due within the next 24 hours (`DueSoon`), or
- Already past their due date (`Overdue`)

For each one, it creates an in-app notification — but only once per 12-hour cooldown window per task, so you don't get spammed every time the job runs. You can watch this job run (and trigger it manually) from the Hangfire Dashboard at `/hangfire`.

## Soft delete

`DELETE /api/tasks/{id}` doesn't actually remove the row — it sets `IsDeleted = true` and hides the task from all normal queries via an EF Core global query filter. This means:

- Deleted tasks disappear from `GET /api/tasks` and `GET /api/tasks/{id}` immediately
- They're still recoverable via `GET /api/tasks/deleted` → `POST /api/tasks/{id}/restore`
- `DELETE /api/tasks/{id}/permanent` is the only way to actually remove the row, and it requires the task to already be in the trash (a safety check against accidental permanent deletion)

## Example: paginated, filtered, sorted list

```
GET /api/tasks?search=plants&priority=High&sortBy=DueDate&descending=false&pageSize=20
```

```json
{
  "items": [ ... ],
  "pageNumber": 1,
  "pageSize": 20,
  "totalCount": 4,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

## Notes on design decisions

- **DTOs instead of exposing entities directly** — keeps the API contract stable even if the database schema changes later.
- **Manual FluentValidation instead of the old `FluentValidation.AspNetCore` auto-validation package** — that package is no longer recommended by the FluentValidation team for new projects (it can't run async rules, among other limitations). Each action calls `this.ValidateAsync(validator, dto)` explicitly and returns early on failure — more visible, and works the same way in both controllers and tests.
- **Per-user scoping everywhere** — tasks and notifications are always filtered by the authenticated user's id, so one user can never read or modify another's data, even by guessing an id.
- **BCrypt for password hashing** — never store plain-text passwords.
- **Strict validation over silent clamping** — `pageSize` used to be silently clamped to a max of 50 in the controller; it's now rejected outright by the validator if it's out of range. Silently "fixing" an out-of-range value means the client gets back something other than what they asked for with no indication anything changed — an explicit 400 is clearer.
- **Search uses plain `string.Contains`, not `EF.Functions.Like`** — `EF.Functions.Like` isn't supported by the EF Core InMemory provider used in tests, and `string.Contains(value, StringComparison...)` overloads don't translate to SQL at all. Plain `Contains(string)` is the one method EF Core can translate to a real SQL `LIKE` *and* run correctly against InMemory for tests.
- **Soft delete via a global query filter** — rather than remembering to add `WHERE IsDeleted = 0` to every query by hand, the filter is defined once on the `DbContext` and applies everywhere automatically; `IgnoreQueryFilters()` is used explicitly only in the few places that need to see trashed rows (the trash list, restore, and permanent delete endpoints).
- **In-memory Hangfire storage for the "Testing" environment** — integration tests don't need a real SQL Server connection just to satisfy Hangfire's startup requirements.

## Possible next steps

- Add refresh tokens so users don't have to re-login every hour
- Add a `Categories` or `Tags` table for organizing tasks
- Send real email notifications (currently in-app only) via a pluggable `INotificationSender`
- Add async, database-backed validation rules (e.g. checking email/username availability inside the validator itself, rather than as separate checks in the controller)
- Containerize with Docker for easier setup
- Protect the Hangfire Dashboard with authentication before deploying anywhere public
