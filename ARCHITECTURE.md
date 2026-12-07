# BodyProject — Architecture

> Describes the code as it exists on branch `dev` (including uncommitted working-tree changes at the time of writing). Where the code is inconsistent, that is called out rather than smoothed over — see [§9 Known inconsistencies](#9-known-inconsistencies).

## 1. Overview

BodyProject is a **gym management system** ("GMS" — the database name in `appsettings.json`). It is a server-rendered **ASP.NET Core 8 MVC** application backed by **SQL Server**, covering:

| Area | Controllers |
|---|---|
| Members & memberships | `MemberController`, `MembershipController`, `ClassesController`, `SlotController`, `TrainerController` |
| Money | `PaymentController`, `PettyCashController`, `OrderController`, `ProductController`, `CategoryController` |
| Attendance (ZKTeco biometric devices) | `AttendenceController`, `DeviceConfigController`, `ApiController` (`/api/gmsa/sync-device`) |
| Reporting | `DashboardController`, `ReportController` |
| Admin | `AccountController`, `UserController`, `RoleController`, `LanguageController` |

A hosted background worker (`GymBackgroundWorker`) runs DB-configured cron jobs (auto-deactivate inactive members, fee reminders).

---

## 2. Solution structure

```
BodyProject.sln
├── Core/                         # Domain + data + shared utilities (no project refs)
│   ├── Contants/                 #   Alert.cs (ns Core.Contants), EnumUtils.cs, StringConstant.cs (ns Core.Constants)
│   ├── Data/
│   │   ├── Common/HasId.cs       #   HasId / HasIdDate base entities
│   │   ├── DataContext/ApplicationDBContext.cs
│   │   ├── DTO/                  #   *VM view models + FilterVM/SearchParams
│   │   └── Entities/             #   EF entities (User/Role extend Identity)
│   ├── Migrations/               #   EF Core migrations (52 files + snapshot)
│   ├── Paging/                   #   IPagedList<T>, PagedList<T>
│   └── Utils/                    #   ResultModel, ListModel, MappingRegister, BaseUtil, PredicateBuilder, Config, ServiceActivator, ExportUtility…
├── Repository/                   # Data access → Core
│   ├── IRepository/              #   IRepositoryBase<T>, I{Entity}Repository
│   └── Repository/               #   RepositoryBase<T>, {Entity}Repository
├── UnitofWork/                   # Aggregates repositories → Repository
│   ├── IUnitOfWork.cs
│   └── UnitOfWork.cs
├── Service/                      # Business logic → Core, UnitofWork
│   ├── IServices/                #   I{Feature}Service
│   └── Services/                 #   {Feature}Service, GymBackgroundWorker, ZktecoService
└── BodyProject/                  # Web host (MVC) → Core, Service
    ├── Controllers/              #   BaseController + feature controllers + ApiController
    ├── Extensions/               #   ControllerExtensions (TempData alerts)
    ├── Infrastructure/           #   DependencyRegister, IdentityRegister, RoutingRegister, RazorPage, Permission, CheckPermission(SecurityMiddleware)
    ├── Middleware/               #   LoggingMiddleware, GlobalCutomMiddleware
    ├── Models/                   #   DataTableModel, ErrorViewModel, ILocalizedLocaleModel
    ├── Views/{Feature}/          #   Index, _CreateOrUpdate, Create/Edit wrappers
    ├── Views/Shared/             #   _Layout, _Navigation, _Alerts, _Breadcrumb, _PagedList…
    ├── wwwroot/                  #   Admin theme assets (Bootstrap 5, DataTables, SweetAlert2, ApexCharts…)
    ├── Program.cs
    └── appsettings*.json
```

### Layer responsibilities

| Layer | Responsible for | Must not | References |
|---|---|---|---|
| **Core** | Entities, DTOs (`*VM`), `ApplicationDbContext`, migrations, AutoMapper config, constants, helpers | Depend on any other project | — |
| **Repository** | Generic CRUD/query over `DbSet<T>` (EF Core) + a few raw Dapper queries | Call `SaveChanges` (except `UpdateAll` — see §9) | Core |
| **UnitofWork** | Single entry point to every repository; owns `SaveChanges` | Contain logic | Repository |
| **Service** | Business rules, mapping entity ⇄ VM, audit fields, wrapping results in `ResultModel` | Touch `HttpContext` (user id is passed in via `UserId` property) | Core, UnitofWork |
| **BodyProject** | HTTP, auth, model binding, views, alerts, DI composition root | Access repositories directly | Core, Service |

```mermaid
graph TD
    Web["BodyProject<br/>(MVC host: Controllers, Views, DI, Middleware)"]
    Svc["Service<br/>(IServices / Services / BackgroundWorker)"]
    UoW["UnitofWork<br/>(IUnitOfWork / UnitOfWork)"]
    Repo["Repository<br/>(IRepositoryBase&lt;T&gt; / RepositoryBase&lt;T&gt;)"]
    Core["Core<br/>(Entities, DTOs, DbContext, Utils, Migrations)"]
    DB[("SQL Server<br/>tbl* tables + AspNet* Identity tables")]

    Web --> Svc
    Web --> Core
    Svc --> UoW
    Svc --> Core
    UoW --> Repo
    Repo --> Core
    Core -->|EF Core 8 / Dapper| DB
```

---

## 3. Request flow

Example: `GET /pettycash/index` → list petty cash with filters (`BodyProject/Controllers/PettyCashController.cs`, `Service/Services/PettyCashService.cs`).

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser
    participant C as PettyCashController
    participant S as PettyCashService
    participant U as UnitOfWork
    participant R as PettyCashRepository<br/>(RepositoryBase<PettyCash>)
    participant D as ApplicationDbContext
    participant SQL as SQL Server

    B->>C: GET /pettycash/index?Start&End&SearchBy
    Note over C: [Authorize] cookie check<br/>raw search → JSON List<SearchParams>
    C->>S: Get(pageIndex, pageSize, FilterVM)
    Note over S: predicate = x => x.DeletedOn == null<br/>.And(date range)<br/>BaseUtil.AddSearchCriteria<PettyCash>
    S->>U: PettyCashRepository
    U-->>S: lazily new PettyCashRepository(_db)
    S->>R: Get(predicate, pageIndex, pageSize, x => x.User)
    R->>D: Set<PettyCash>().AsNoTracking().Include().Where().OrderByDescending(Id).Skip().Take()
    D->>SQL: SELECT … FROM tblPettyCash
    SQL-->>S: rows
    S->>R: CountAsync(predicate)
    Note over S: _mapper.Map<IEnumerable<PettyCashVM>><br/>ResultModel{Success, Data = ListModel<PettyCashVM>}
    S-->>C: ResultModel
    C->>S: GetCashOnHand(start, end)
    S-->>C: ResultModel{Data = PettyCashMetricsVM}
    Note over C: ViewBag.* for filters/metrics
    C-->>B: View(ListModel<PettyCashVM>) → Index.cshtml
```

Write flow (`POST Create/Edit`): controller checks `ModelState.IsValid` → `service.CreateOrUpdate(vm)` → service maps VM → entity, sets audit fields from `UserId`, calls `Insert`/`Update` → `await _unitOfWork.CompleteAsync()` → `ResultModel.Success = record > 0` → controller calls `this.Success(msg)` and `RedirectToAction(nameof(Index))` (PRG), or `this.Danger(msg)` and re-renders the form.

Delete flow: SweetAlert confirm in the view → AJAX `POST ./Delete?id=` → controller returns `Ok(await service.Delete(id))` → service soft-deletes (`DeletedOn`, `IsActive=false`, `DeletedBy`) → JS reads `result.success` / `result.message` (camelCase JSON).

---

## 4. Tech stack

From the `.csproj` files. All projects target **`net8.0`** with `Nullable` and `ImplicitUsings` enabled.

| Package | Version | Project(s) | Used for |
|---|---|---|---|
| Microsoft.EntityFrameworkCore | 8.0.8 | Core | ORM |
| Microsoft.EntityFrameworkCore.SqlServer | 8.0.8 | Core | SQL Server provider |
| Microsoft.EntityFrameworkCore.Tools | 8.0.8 | Core, BodyProject | Migrations CLI |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 8.0.8 | Core | `IdentityDbContext<User, Role, string>` |
| Microsoft.Data.SqlClient | 5.2.2 | Core, BodyProject | ADO.NET driver |
| Dapper | 2.1.35 | Repository | Raw paged SQL in `RepositoryBase` |
| AutoMapper | 13.0.1 | Core, Service, BodyProject | Entity ⇄ VM mapping |
| Serilog.AspNetCore | 8.0.2 | BodyProject | File/console logging |
| Quartz | 3.18.1 | Service | `CronExpression` parsing in `GymBackgroundWorker` (scheduler itself not used) |
| Cronos | 0.13.0 | BodyProject | Referenced, **no usages found** |
| EPPlus | 7.3.1 | Core | Excel export (`ExportUtility`) |
| Newtonsoft.Json | 13.0.3 | Core | `SearchBy` JSON, TempData alerts |
| ZKemkeeper | 1.0.2 | Service, BodyProject | ZKTeco attendance device SDK (COM) — reason for `PlatformTarget x86` |
| Microsoft.AspNetCore.Identity | 2.2.0 | Service | Legacy package |
| Microsoft.AspNetCore.Http.Abstractions | 2.2.0 | Core | Legacy package (`IFormFile`, `HttpContext` in Core utils) |
| Microsoft.Extensions.Caching.Abstractions | 8.0.0 | Service | `IMemoryCache` in `LocalizationService` |

Front end: admin theme in `wwwroot/assets` — Bootstrap 5, jQuery, DataTables, SweetAlert2, ApexCharts, Tabler icons (`ti ti-*`). No bundler/npm.

---

## 5. Startup & middleware pipeline

`BodyProject/Program.cs` (order as written):

| # | Step | Source |
|---|---|---|
| 1 | `new IdentityRegister(builder)` — `AddDbContext` (SQL Server, retry ×10), `AddIdentity<User, Role>`, password/lockout options | `Infrastructure/IdentityRegister.cs` |
| 2 | `AddDistributedMemoryCache` + `AddSession` (30 min idle) | `Program.cs` |
| 3 | `AddControllersWithViews`, `AddHttpContextAccessor` | `Program.cs` |
| 4 | `new DependencyRegister(builder)` — static `Config`, AutoMapper, ProblemDetails, lowercase URLs, Serilog, hosted worker, repositories, services | `Infrastructure/DependencyRegister.cs` |
| 5 | `UseExceptionHandler("/Error/NotFound")` + `UseHsts` (non-Development only) | `Program.cs` |
| 6 | `UseHttpsRedirection` → `UseStaticFiles` → `UseStatusCodePagesWithReExecute("/Error/NotFound")` | `Program.cs` |
| 7 | `UseRouting` → `UseSession` → `UseAuthentication` → `UseAuthorization` | `Program.cs` |
| 8 | `RoutingRegister.RegisterRoutes(app)` → `UseEndpoints`: `default` `{controller=Account}/{action=Login}`, `admin-dashboard`, `login` | `Infrastructure/RoutingRegister.cs` |
| 9 | `UseGloablCustomMiddleware()` → `LoggingMiddleware` | `Middleware/GlobalCutomMiddleware.cs` |
| 10 | `ServiceActivator.Configure(app.Services)`; `SiteUrl.FilePath = ContentRootPath` | `Program.cs` |

Commented-out / disabled in startup: `UseSecurityMiddleware()` (permission checks), `new Permission(services)` (permission seeding), Facebook/Google external login, memory cache.

### Configuration keys (`appsettings.json`)

| Key | Read by |
|---|---|
| `ConnectionStrings:DefaultConnection` | `IdentityRegister`, `ApplicationDbContext.OnConfiguring` (via static `Config.config`) |
| `SiteUrl` | `DependencyRegister` → `Config.url` → `DefaultString.Profile` |
| `DefaultPass` (Development file only) | `DefaultString.Password` |
| `ZKTecoDevice:IpAddress`, `ZKTecoDevice:Port` | `ApiController.SyncDevice` |
| `Serilog`, `Logging` | `DependencyRegister` logging setup |
| `AccessCode`, `ApplicationSettings:*` | Present in config; usages not traced in this audit |

---

## 6. Conventions

### Naming

| Thing | Convention | Example |
|---|---|---|
| Entity | Singular PascalCase, inherits `HasIdDate` (or `HasId`) | `Core/Data/Entities/PettyCash.cs` |
| Table | `tbl{EntityName}` via `ToTable` in `OnModelCreating` | `builder.Entity<PettyCash>().ToTable($"tbl{nameof(PettyCash)}")` |
| `DbSet` | Entity name, singular (exceptions: `DbSet<Setting> Settings`, `DbSet<MemberClassMapping> MemberClass`; entity class `Permissions` is itself plural) | `public DbSet<PettyCash> PettyCash` |
| DTO / view model | `{Entity}VM` in `Core.Data.DTO` | `PettyCashVM`, `MemberVM` |
| Repository | `I{Entity}Repository : IRepositoryBase<{Entity}>` / `{Entity}Repository` | `IPettyCashRepository` |
| UoW property | `{Entity}Repository` | `_unitOfWork.PettyCashRepository` |
| Service | `I{Feature}Service` / `{Feature}Service` in `Service.IServices` / `Service.Services` | `IPettyCashService` |
| Controller | `{Feature}Controller : BaseController` | `PettyCashController` |
| Views | `Views/{Feature}/Index.cshtml` + `_CreateOrUpdate.cshtml` (+ optional `Create`/`Edit` wrappers) | `Views/PettyCash/` |
| Private fields | `_camelCase` | `_unitOfWork`, `_resultModel` |
| Migrations | `{timestamp}_{Name}` in `Core/Migrations` | `20260702182709_AddFeeReminders` |

### Standard service shape

```csharp
public interface I{Feature}Service
{
    string UserId { get; set; }                                       // set by controller before writes
    ResultModel Get();                                                // all non-deleted, mapped to VM list
    ResultModel Get(int id);
    Task<ResultModel> Get(int pageIndex, int pageSize, FilterVM? model); // Data = ListModel<VM>
    Task<ResultModel> CreateOrUpdate({Entity}VM model);              // Id == 0 → insert
    Task<ResultModel> Delete(int id);                                 // soft delete
}
```

Every method: `try { … _resultModel.Success = …; _resultModel.Message = MessageString.X; } catch (Exception ex) { _logger.LogError(LogString.Error, ex); _resultModel.Message = MessageString.ServerError; } return _resultModel;`

### Other conventions

| Concern | Convention | Where |
|---|---|---|
| DI registration | Explicit `services.AddScoped<IX, X>()` lines grouped in `#region Repository` / `#region Services` | `DependencyRegister.cs` |
| Repository access | Services use **only** `IUnitOfWork` properties; repositories are `new`'d inside the UoW, not resolved from DI | `UnitOfWork.cs` |
| Persisting | `await _unitOfWork.CompleteAsync()`; success = `record > 0` | `PettyCashService.CreateOrUpdate` |
| Audit fields | Insert: `CreatedOn = DateTime.Now`, `CreatedBy = UserId`, `IsActive = true`. Update: `UpdatedOn`, `UpdatedBy` | `PettyCashService`, `MemberService` |
| Soft delete | `repo.SoftDelete(entity, UserId)` sets `DeletedOn`/`IsActive=false`/`DeletedBy` by reflection; queries filter `x.DeletedOn == null` | `RepositoryBase.SoftDelete` |
| Update strategy | Either load-and-patch (`GetFirst` → set fields → `Update(exist)`) **or** map-whole-VM and copy `CreatedBy/On` from the existing row | `PettyCashService` vs `MemberService` |
| Mapping | `config.CreateMap<E, EVM>().ReverseMap()` in one `MappingRegister`; flattening used (e.g. `PettyCashVM.UserName` ← `PettyCash.User.Name`) | `Core/Utils/MappingRegister.cs` |
| Current user | `service.UserId = User.Claims.FirstOrDefault()!.Value` (relies on `NameIdentifier` being the first claim, set in `AccountController.Login`) | `MemberController.Create` |
| User feedback | `this.Success(msg)` / `this.Danger(msg)` / `this.Warning(msg)` → TempData JSON → `_Alerts` partial | `Extensions/ControllerExtensions.cs`, `Views/Shared/_Alerts.cshtml` |
| Filtering | `FilterVM { Start, End, SearchBy (JSON List<SearchParams>), SortBy, SortDirection }` → `BaseUtil.AddSearchCriteria<T>` | `Core/Data/DTO/FilterVM.cs`, `Core/Utils/BaseUtil.cs` |
| Messages | String constants in `MessageString` (no localization in services) | `Core/Contants/StringConstant.cs` |
| Sequential codes | `NextNo` table; `CodeService.GetCode(TransType.X)` on GET Create, `UpdateCode` after successful save | `MemberController` |
| Routing | Conventional `{controller}/{action}`, lowercase URLs; views link with `~/{Controller}/{Action}` | `RoutingRegister.cs`, `_Navigation.cshtml` |
| Menu | Hard-coded `<li>` links in `_Navigation.cshtml` | `Views/Shared/_Navigation.cshtml` |

---

## 7. Cross-cutting concerns

| Concern | Implementation | Notes |
|---|---|---|
| **Authentication** | ASP.NET Core Identity, cookie scheme `Identity.Application`. `User : IdentityUser`, `Role : IdentityRole` with audit fields. On login, user is re-signed-in with claims `NameIdentifier`, `Name`, `Role` | `IdentityRegister.cs`, `AccountController.Login` |
| **Authorization** | `[Authorize]` on some controllers (`PettyCash`, `Payment`, `Membership`, `Attendence`, `Role`); `[AllowAnonymous]` on `Account` actions and all `ApiController` endpoints. Role/permission tables (`tblPermissions`, `tblPermissionRoleMapping`) exist, but enforcing middleware is disabled | `Infrastructure/CheckPermission.cs` (class `SecurityMiddleware`) |
| **Logging** | `ILogger<T>` injected into services (category is usually the *entity* type, e.g. `ILogger<PettyCash>`). Serilog file sink `logs\logs-{date}.log` + console + debug. `LoggingMiddleware` writes `ActivityLog` rows and `Meta/logs/log.json` | `DependencyRegister.cs`, `Middleware/LoggingMiddleware.cs` |
| **Error handling** | Services swallow exceptions and return `ResultModel{Success=false, Message=ServerError}`. Controllers wrap in try/catch → `this.Danger(...)`. Global: `UseExceptionHandler`/`UseStatusCodePagesWithReExecute` → `/Error/NotFound`; `AddProblemDetails()` registered | `PettyCashService`, `Program.cs` |
| **Validation** | `ModelState.IsValid` in POST actions; DataAnnotations only on some VMs (`LoginVM`, `UserVM`, `DeviceConfigVM`, …); most form rules are HTML `required` attributes. `[ValidateAntiForgeryToken]` on form POSTs (not on AJAX `Delete`) | `MemberController.Create`, `Views/PettyCash/_CreateOrUpdate.cshtml` |
| **DB access** | EF Core via `RepositoryBase<T>`; reads are `AsNoTracking`. Dapper used for `GetAllPaged*` over the same connection. SQL retry on failure (10 retries, 2 s) | `RepositoryBase.cs`, `IdentityRegister.cs` |
| **Background jobs** | `GymBackgroundWorker : BackgroundService` — seeds `ScheduleJob` rows, polls every minute, evaluates Quartz cron expressions, resolves `IUnitOfWork` from a new scope | `Service/Services/GymBackgroundWorker.cs` |
| **Localization** | `RazorPage<TModel>.T("key")` → `LocalizationService.GetResource(key, languageId)` (language from `LanguageId` cookie); service resolves dependencies through static `ServiceActivator` scopes | `Infrastructure/RazorPage.cs`, `Service/Services/LocalizationService.cs` |
| **Files** | `IFileService.UploadFileLocalUrl(file, SitePath.X, …)`; paths in `SitePath` constants under `wwwroot/Uploads` | `MemberService.CreateOrUpdate` |
| **Static config** | `Core.Utils.Config` (`env`, `url`, `config`) populated in `DependencyRegister`, read from Core/Service code | `Core/Utils/Config.cs` |

---

## 8. Data model notes

- `ApplicationDbContext : IdentityDbContext<User, Role, string>`; `OnModelCreating` calls `ApplyConfigurationsFromAssembly` (no `IEntityTypeConfiguration` classes exist), `base.OnModelCreating`, then `ToTable("tbl…")` for every custom entity.
- `User`/`Role` are mapped to `tblUser`/`tblRole`; other Identity tables keep default `AspNet*` names.
- Keys: `int Id` identity on all `HasId` entities; `string` (GUID) on `User`/`Role`.
- Relationships use explicit FK properties + `[ForeignKey(nameof(X))]` and `virtual` navigation properties (e.g. `PettyCash.ProcessedBy` → `User`).
- Migrations live in `Core` (`Core/Migrations`), first one `20240916070109_Intial`.

---

## 9. Known inconsistencies

These exist in the code today. They are documented so they are not copied without thought; see also the gotchas in `BOILERPLATE_GUIDE.md`.

### Probable bugs

| Issue | Location |
|---|---|
| `PettyCashController` never sets `_pettyCashService.UserId` → `CreatedBy`, `ProcessedBy`, `DeletedBy` are null | `Controllers/PettyCashController.cs` |
| No `[Authorize]` on `Member`, `Trainer`, `Slot`, `Classes`, `User`, `Dashboard`, `Report`, `Product`, `Category`, `Order`, `DeviceConfig`, `Language` controllers, and no global policy; `User.Claims.FirstOrDefault()!` throws for anonymous users | `Controllers/*` |
| `/Error/NotFound` is the exception & status-code handler path, but no `ErrorController` exists | `Program.cs` |
| Non-admin login redirects to `PublicProfile/Index`, which does not exist | `AccountController.Login` |
| `LocalizationService` resolves `ILocaleStringResourceRepository` from DI, but it is not registered (returns null) | `LocalizationService.cs`, `DependencyRegister.cs` |
| `IClassScheduleService` has an implementation but no DI registration | `DependencyRegister.cs` |
| `LoggingMiddleware` is added *after* `UseEndpoints`, so it only runs for requests no endpoint matched; it also indexes `Path.Split("/")[2]`, which throws on single-segment paths (caught and logged as Fatal) | `Program.cs`, `LoggingMiddleware.cs` |
| `PettyCash` views don't render `_Alerts`, so `this.Success/Danger` messages from that controller are not displayed on those pages | `Views/PettyCash/*` |

### Risky base-class behaviour

| Issue | Location |
|---|---|
| `GetFirst(Func<T,bool>)` takes a `Func`, not an `Expression` → evaluated in memory after streaming the table | `RepositoryBase.GetFirst` |
| `Get(...)` returns `IEnumerable<T>` → subsequent `.Sum/.Where/.Count` run in memory | `RepositoryBase.Get`, `PettyCashService.GetCashOnHand` |
| `ConvertExpressionToSql` interpolates values into SQL (injection risk) and supports only `x.Prop == constant` | `RepositoryBase.GetAllPagedAsync(condition, …)` |
| Dapper queries assume `tbl{EntityName}`; `Setting` is mapped to `tblSettings` | `RepositoryBase.GetAllPaged*` |
| `UpdateAll` calls `SaveChanges()` inside the repository (bypasses UoW) and calls `UpdateRange` twice | `RepositoryBase.UpdateAll` |
| Services hold one `_resultModel` field; two calls on the same (scoped) service instance return the *same* object | `PettyCashService`, `MemberService` |
| `UnitOfWork.Dispose()` disposes the DI-owned `ApplicationDbContext` | `UnitOfWork.cs` |

### Style / structure drift

| Issue | Examples |
|---|---|
| Controllers inherit `Controller` *or* `BaseController` | `CategoryController : Controller` vs `PettyCashController : BaseController` |
| Primary constructors *and* classic constructors | `MemberRepository(ApplicationDbContext context)` vs `PettyCashRepository` |
| Three create/edit view styles | `PettyCash/_CreateOrUpdate` only; `Member/Create`+`Edit`+`_CreateOrUpdate`; `Category/AddOrEdit` |
| Folder/namespace mismatch | `Core/Contants/Alert.cs` → `Core.Contants`; `StringConstant.cs` → `Core.Constants`; `Core/Utils/ServiceActivator.cs` → `Core.Helper`; `CheckPermission.cs` contains `SecurityMiddleware` |
| 19 repositories registered in DI but services only reach them via the UoW (29 repos) | `DependencyRegister.cs`, `IUnitOfWork.cs` |
| AutoMapper registered twice (singleton from `MappingRegister` + `AddAutoMapper(assemblies)` with no `Profile`s) | `DependencyRegister.cs` |
| Serilog configured in three places (appsettings, `DependencyRegister`, per-request in middleware) | — |
| `ApplicationDbContext` has a parameterless ctor reading static `Config`, and is `new`'d in `Program.cs` and middleware | `Program.cs`, `LoggingMiddleware.cs`, `CheckPermission.cs` |
| Logger category is the entity type, not the service type | `ILogger<PettyCash>` in `PettyCashService` |
| `Cronos` referenced but unused; Quartz used only for `CronExpression` | `BodyProject.csproj`, `GymBackgroundWorker.cs` |
| Constants file contains strings from an unrelated project (QR/voucher/"Dawlance" templates) | `StringConstant.cs` |
| No test project; `.github/workflows/` is empty; `README.md` is a single heading | — |

### Security

`appsettings.json` / `appsettings.Development.json` are committed with a real SQL connection string (including `sa` password), `DefaultPass`, and `ApplicationSettings:SecretKey`. Consider moving these to user-secrets / environment variables and rotating them.
