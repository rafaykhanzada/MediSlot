# MediSlot

ASP.NET Core 8 MVC on the 5-layer BodyProject architecture:
`Core → Repository → UnitofWork → Service → MediSlot (web)`.

- **Why it's built this way:** [ARCHITECTURE.md](ARCHITECTURE.md)
- **How to add a feature:** [BOILERPLATE_GUIDE.md §5](BOILERPLATE_GUIDE.md#5-worked-example--add-a-supplier-feature-end-to-end), and check the gotchas in §7

## Prerequisites

- .NET 8 SDK (pinned by `global.json`)
- SQL Server. The Development connection string uses `Server=.` with Windows auth. Change it in `MediSlot/appsettings.Development.json`.

## First run

Set `DefaultPass` (the seeded accounts' password) and `DefaultAdminEmail` in `MediSlot/appsettings.json` first.

```bash
dotnet tool restore                                   # local dotnet-ef 8.0.8
dotnet ef database update --project Core --startup-project MediSlot
dotnet run --project MediSlot
```

On startup the app seeds the roles `Admin`, `User` and `Guest`, plus the user **`admin`** (email `admin@aims.local`) with the password from `DefaultPass`.
The password policy needs at least 5 characters, with an uppercase letter, a lowercase letter and a digit.

## Running the tests

```bash
dotnet test MediSlot.Tests
```

`MediSlot.Tests` starts the whole app in memory against a new SQL Server database (`MediSlot_Tests_<timestamp>`, on the server in `MediSlot/appsettings*.json`). It applies every migration, lets startup seed the demo data, and runs about 290 tests, one file per module under `MediSlot.Tests/Modules`. The database is dropped afterwards.

- `MEDISLOT_TEST_SQL`: a connection string for a different server (the database name is replaced).
- `MEDISLOT_KEEP_TEST_DB=1`: keep the test database for inspection.

## Documentation

The in-app docs are at `/docs` (no sign-in needed): guides for each role and the API reference. Each guide is a Razor partial in `MediSlot/Views/Docs/Guides/`, listed in `MediSlot/Docs/DocsCatalog.cs`. Set `Docs:SupportEmail` and `Docs:EditUrl` in configuration to show the support and edit links.

## Adding a migration

Migrations live in `Core/Migrations`:

```bash
dotnet ef migrations add <Name> --project Core --startup-project MediSlot
dotnet ef database update      --project Core --startup-project MediSlot
```

## Where this base differs from the guide

| Change | Why |
|---|---|
| `<FrameworkReference Include="Microsoft.AspNetCore.App" />` in Core and Service instead of `Microsoft.AspNetCore.Http.Abstractions` / `Microsoft.AspNetCore.Identity` 2.2.0 | The G13 alternative. The 2.2.0 packages pull in a vulnerable `System.Text.Encodings.Web 4.5.0` |
| Global fallback auth policy (`Program.cs`) | The checklist's auth decision. Every endpoint requires login unless it is marked `[AllowAnonymous]`, which avoids G12 |
| Login uses `PasswordSignInAsync` without re-signing with custom claims | Identity already emits `NameIdentifier` first. Keeping its security-stamp claim stops the cookie being rejected after 30 min |
| `BaseController.CurrentUserId` | Looks up the user id by claim type. Use it for `service.UserId = CurrentUserId;` (G9) |
| `ErrorController.NotFound`, `ISeedService` | Checklist items: the error handler target (G10) and admin/role seeding |
| `Core/Paging/PagedList.cs` written fresh | The guide says to copy it from the source repo, which isn't available here |
| Lightweight Bootstrap 5 shell instead of the admin theme | The theme isn't available. It keeps the `pc-*` / `avtar` / `_Breadcrumb` / `_Alerts` hooks the guide's views use |
