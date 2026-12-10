# Boilerplate Guide — new project on the BodyProject architecture

Spin up a new ASP.NET Core 8 MVC solution with the same 5-layer layout as BodyProject (`Core → Repository → UnitofWork → Service → Web`). See `ARCHITECTURE.md` for the *why*; this file is the *how*.

**Rules used here**

- Code blocks marked **(verbatim)** are copied from this repo unchanged. Do not "fix" them silently — the ⚠️ callouts and [§6 Gotchas](#6-gotchas) explain the sharp edges so you can decide.
- Blocks marked **(skeleton)** are real files with feature-specific lines and commented-out dead code removed.
- `MyApp` = your web project name. Layer project names are kept identical to this repo (`Core`, `Repository`, `UnitofWork`, `Service`) so namespaces match.
- Where this repo has several styles, the guide follows the `PettyCash`/`Member` style: `BaseController`, `[Authorize]`, `_CreateOrUpdate.cshtml`, controller sets `service.UserId`.

---

## 1. Scaffold the solution

```bash
dotnet new sln -n MyApp

dotnet new classlib -n Core        -f net8.0
dotnet new classlib -n Repository  -f net8.0
dotnet new classlib -n UnitofWork  -f net8.0
dotnet new classlib -n Service     -f net8.0
dotnet new mvc      -n MyApp       -f net8.0

dotnet sln add Core Repository UnitofWork Service MyApp

dotnet add Repository reference Core
dotnet add UnitofWork reference Repository
dotnet add Service    reference Core UnitofWork
dotnet add MyApp      reference Core Service
```

Delete the template `Class1.cs` files. Every `.csproj` should have:

```xml
<TargetFramework>net8.0</TargetFramework>
<ImplicitUsings>enable</ImplicitUsings>
<Nullable>enable</Nullable>
```

### NuGet packages (versions as used in this repo)

| Project | Package | Version | Required? |
|---|---|---|---|
| Core | Microsoft.EntityFrameworkCore | 8.0.8 | ✅ |
| Core | Microsoft.EntityFrameworkCore.SqlServer | 8.0.8 | ✅ |
| Core | Microsoft.EntityFrameworkCore.Tools | 8.0.8 (`PrivateAssets=all`) | ✅ migrations |
| Core | Microsoft.AspNetCore.Identity.EntityFrameworkCore | 8.0.8 | ✅ |
| Core | Microsoft.Data.SqlClient | 5.2.2 | ✅ |
| Core | AutoMapper | 13.0.1 | ✅ |
| Core | Newtonsoft.Json | 13.0.3 | ✅ (`SearchBy` JSON, alerts) |
| Core | Microsoft.AspNetCore.Http.Abstractions | 2.2.0 | ✅ (see Gotcha G13) |
| Core | EPPlus | 7.3.1 | optional (Excel export) |
| Repository | Dapper | 2.1.35 | ✅ (`RepositoryBase` uses it) |
| Service | AutoMapper | 13.0.1 | ✅ |
| Service | Microsoft.AspNetCore.Identity | 2.2.0 | ✅ (see Gotcha G13) |
| Service | Microsoft.Extensions.Caching.Abstractions | 8.0.0 | optional (localization cache) |
| Service | Quartz | 3.18.1 | optional (cron parsing in background worker) |
| MyApp | AutoMapper | 13.0.1 | ✅ |
| MyApp | Serilog.AspNetCore | 8.0.2 | ✅ |
| MyApp | Microsoft.Data.SqlClient | 5.2.2 | ✅ |
| MyApp | Microsoft.EntityFrameworkCore.Tools | 8.0.8 (`PrivateAssets=all`) | ✅ |
| Service, MyApp | ZKemkeeper | 1.0.2 | domain-specific (ZKTeco devices; forces `PlatformTarget x86`) |

```bash
cd Core
dotnet add package Microsoft.EntityFrameworkCore --version 8.0.8
dotnet add package Microsoft.EntityFrameworkCore.SqlServer --version 8.0.8
dotnet add package Microsoft.EntityFrameworkCore.Tools --version 8.0.8
dotnet add package Microsoft.AspNetCore.Identity.EntityFrameworkCore --version 8.0.8
dotnet add package Microsoft.Data.SqlClient --version 5.2.2
dotnet add package AutoMapper --version 13.0.1
dotnet add package Newtonsoft.Json --version 13.0.3
dotnet add package Microsoft.AspNetCore.Http.Abstractions --version 2.2.0
cd ../Repository && dotnet add package Dapper --version 2.1.35
cd ../Service
dotnet add package AutoMapper --version 13.0.1
dotnet add package Microsoft.AspNetCore.Identity --version 2.2.0
cd ../MyApp
dotnet add package AutoMapper --version 13.0.1
dotnet add package Serilog.AspNetCore --version 8.0.2
dotnet add package Microsoft.Data.SqlClient --version 5.2.2
dotnet add package Microsoft.EntityFrameworkCore.Tools --version 8.0.8
```

### Target folder layout

```
Core/
  Contants/        Alert.cs, StringConstant.cs, EnumUtils.cs
  Data/Common/     HasId.cs
  Data/DataContext/ApplicationDBContext.cs
  Data/DTO/        FilterVM.cs, {Entity}VM.cs
  Data/Entities/   User.cs, Role.cs, {Entity}.cs
  Paging/          IPagedList.cs, PagedList.cs
  Utils/           Config.cs, ResultModel.cs, ListModel.cs, PredicateBuilder.cs, BaseUtil.cs, MappingRegister.cs, ServiceActivator.cs
Repository/
  IRepository/     IRepositoryBase.cs, I{Entity}Repository.cs
  Repository/      RepositoryBase.cs, {Entity}Repository.cs
UnitofWork/        IUnitOfWork.cs, UnitOfWork.cs
Service/
  IServices/       I{Feature}Service.cs
  Services/        {Feature}Service.cs
MyApp/
  Controllers/     BaseController.cs, AccountController.cs, {Feature}Controller.cs
  Extensions/      ControllerExtensions.cs
  Infrastructure/  IdentityRegister.cs, DependencyRegister.cs, RoutingRegister.cs
  Views/Shared/    _Layout.cshtml, _Navigation.cshtml, _Alerts.cshtml, _Breadcrumb.cshtml
  Views/{Feature}/ Index.cshtml, _CreateOrUpdate.cshtml
  Program.cs
```

---

## 2. Core layer — copy these

### `Core/Data/Common/HasId.cs` (verbatim)

```csharp
using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace Core.Data.Common
{
    public partial class HasIdDate : HasId
    {
        public DateTime? CreatedOn { get; set; }
        public DateTime? UpdatedOn { get; set; } = DateTime.Now;
        public DateTime? DeletedOn { get; set; }
        public string? CreatedBy { get; set; }
        public string? UpdatedBy { get; set; }
        public string? DeletedBy { get; set; }
        public bool IsActive { get; set; }
    }
    public partial class HasId
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
    }
}
```

### `Core/Data/Entities/User.cs` and `Role.cs` (verbatim; drop `FcmToken`/`Code`/`UserType`/`AuthType` if not needed)

```csharp
using Microsoft.AspNetCore.Identity;

namespace Core.Data.Entities
{
    public class User:IdentityUser
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? UserType { get; set; }
        public string? AuthType { get; set; }
        public string? Image { get; set; }
        public DateTime? CreatedOn { get; set; }
        public DateTime? UpdatedOn { get; set; }
        public DateTime? DeletedOn { get; set; }
        public string? CreatedBy { get; set; }
        public string? UpdatedBy { get; set; }
        public string? DeletedBy { get; set; }
        public bool IsActive { get; set; }
        public string? FcmToken { get; set; }
    }
}
```

```csharp
using Microsoft.AspNetCore.Identity;

namespace Core.Data.Entities
{
    public class Role:IdentityRole
    {
        public DateTime? CreatedOn { get; set; }
        public DateTime? UpdatedOn { get; set; }
        public DateTime? DeletedOn { get; set; }
        public string? CreatedBy { get; set; }
        public string? UpdatedBy { get; set; }
        public string? DeletedBy { get; set; }
        public bool IsActive { get; set; }
    }
}
```

> The real `Role` also has `ICollection<PermissionRoleMapping>` — add it only if you bring over the permission tables.

### `Core/Utils/Config.cs` (verbatim)

```csharp
using Microsoft.Extensions.Configuration;

namespace Core.Utils
{
    public static class Config
    {
        public static string env { get; set; }
        public static string url { get; set; }
        public static IConfiguration config { get; set; }
    }
}
```

### `Core/Data/DataContext/ApplicationDBContext.cs` (skeleton)

```csharp
using Core.Data.Entities;
using Core.Utils;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Reflection;

namespace Core.Data.DataContext
{
    public class ApplicationDbContext : IdentityDbContext<User, Role, string>
    {
        public ApplicationDbContext()
        { }
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        { }

        public DbSet<Role> Role { get; set; }
        public DbSet<User> User { get; set; }
        // public DbSet<{Entity}> {Entity} { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
                optionsBuilder.UseSqlServer(Config.config.GetSection("ConnectionStrings").GetSection("DefaultConnection").Value);
        }
        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
            base.OnModelCreating(builder);
            builder.Entity<Role>().ToTable($"tbl{nameof(Role)}");
            builder.Entity<User>().ToTable($"tbl{nameof(User)}");
            // builder.Entity<{Entity}>().ToTable($"tbl{nameof({Entity})}");
        }
    }
}
```

### `Core/Utils/ResultModel.cs` + `ListModel.cs` (verbatim)

```csharp
namespace Core.Utils
{
    public class ResultModel
    {
        public bool Success { get; set; }
        public string? Message { get; set; }
        public object Data { get; set; } = new object();
    }
}
```

```csharp
namespace Core.Utils
{
    public class ListModel<T> where T : class
    {
        public ListModel(IEnumerable<T> list, int count)
        {
            List = list;
            Count = count;
        }

        public IEnumerable<T> List { get; set; }
        public int Count { get; set; }
    }
}
```

### `Core/Data/DTO/FilterVM.cs` (verbatim)

```csharp
namespace Core.Data.DTO
{
    public class FilterVM
    {
        public FilterVM()
        {
            SearchBy = "[]";
        }

        public DateTime? Start { get; set; }
        public DateTime? End { get; set; }
        public string? SearchBy { get; set; }
        public string? SortBy { get; set; }
        public string? SortDirection { get; set; }
    }
    public class SearchParams
    {
        public string? Key { get; set; }
        public string? Value   { get; set; }
        public string? Op   { get; set; }
    }
    public class DateFilterVM
    {
        public DateTime? Start { get; set; }
        public DateTime? End   { get; set; }
    }
}
```

### `Core/Utils/PredicateBuilder.cs` (verbatim)

```csharp
using System.Linq.Expressions;

namespace Core.Utils
{
    // Implementation of PredicateBuilder
    public static class PredicateBuilder
    {
        public static Expression<Func<T, bool>> New<T>(Expression<Func<T, bool>> expr = null)
        {
            return expr ?? (x => true);
        }

        public static Expression<Func<T, bool>> And<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second)
        {
            var param = first.Parameters[0];
            var body = Expression.AndAlso(first.Body, Expression.Invoke(second, param));
            return Expression.Lambda<Func<T, bool>>(body, param);
        }

        public static Expression<Func<T, bool>> Or<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second)
        {
            var param = first.Parameters[0];
            var body = Expression.OrElse(first.Body, Expression.Invoke(second, param));
            return Expression.Lambda<Func<T, bool>>(body, param);
        }
    }
}
```

### `Core/Utils/BaseUtil.cs` — search part (verbatim excerpt)

The real file also has cookie/age/file helpers; this is the part every list page depends on.

```csharp
using Core.Data.DTO;
using Newtonsoft.Json;
using System.Linq.Expressions;

namespace Core.Utils
{
    public static class BaseUtil
    {
        public static Expression<Func<T, bool>> AddSearchCriteria<T>(FilterVM model, Expression<Func<T, bool>> predicate)
        {
            if (string.IsNullOrEmpty(model.SearchBy) || model.SearchBy == "[]")
                return predicate;

            IList<SearchParams> filters = JsonConvert.DeserializeObject<List<SearchParams>>(model.SearchBy);
            if (filters == null || !filters.Any())
                return predicate;

            var parameterExp = Expression.Parameter(typeof(T), "x");
            var propertyCache = typeof(T).GetProperties().ToDictionary(p => p.Name, p => p);

            foreach (var criteria in filters)
            {
                if (!propertyCache.TryGetValue(criteria.Key, out var propertyInfo))
                    continue;

                var propertyExp = Expression.Property(parameterExp, propertyInfo);
                var propertyType = propertyInfo.PropertyType;

                Expression comparisonExp = null;
                var value = criteria.Value;

                if (propertyType == typeof(string))
                {
                    comparisonExp = BuildStringComparison(propertyExp, value, criteria.Op);
                    var lambda = Expression.Lambda<Func<T, bool>>(comparisonExp, parameterExp);
                    predicate = predicate.And(lambda);
                }
                else if (TryBuildComparison(propertyExp, value, propertyType, out comparisonExp))
                {
                    var lambda = Expression.Lambda<Func<T, bool>>(comparisonExp, parameterExp);
                    predicate = predicate.And(lambda);
                }
            }

            return predicate;
        }

        private static Expression BuildStringComparison(Expression propertyExp, string value,string method)
        {
            var valueExp = Expression.Constant(value.ToLower());
            var toLowerMethod = typeof(string).GetMethod("ToLower", Type.EmptyTypes);
            var propertyToLowerCase = Expression.Call(propertyExp, toLowerMethod);
            var opMethod = typeof(string).GetMethod(method, new[] { typeof(string) });
            return Expression.Call(propertyToLowerCase, opMethod, valueExp);
        }

        private static bool TryBuildComparison(Expression propertyExp, string value, Type propertyType, out Expression comparisonExp)
        {
            comparisonExp = null;

            if (propertyType == typeof(int) && int.TryParse(value, out int intValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant(intValue));
                return true;
            }
            if (propertyType == typeof(int?) && int.TryParse(value, out intValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant((int?)intValue, typeof(int?)));
                return true;
            }
            if (propertyType == typeof(bool) && bool.TryParse(value, out bool boolValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant(boolValue));
                return true;
            }
            if (propertyType == typeof(DateTime) && DateTime.TryParse(value, out DateTime dateTimeValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant(dateTimeValue.Date));
                return true;
            }
            if (propertyType == typeof(DateTime?) && DateTime.TryParse(value, out dateTimeValue))
            {
                var opt = propertyExp.ToString().Replace("x.", "");
                comparisonExp = opt switch
                {
                    "ValidFrom" => Expression.GreaterThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    "ValidTo" => Expression.LessThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    "startDate" => Expression.GreaterThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    "endDate" => Expression.LessThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    _ => Expression.Equal(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?)))
                };
                return true;
            }

            return false;
        }
    }
}
```

> ⚠️ `criteria.Op` must be the exact name of a `string` method that takes one string (`Contains`, `StartsWith`, `EndsWith`, `Equals`); otherwise `GetMethod` returns null and `Expression.Call` throws. Constants for these live in `OpStrings`.

### `Core/Contants/StringConstant.cs` — the parts services use (verbatim excerpt)

```csharp
namespace Core.Constants
{
    public static class LogString
    {
        public const string Error = "Error";
    }
    public static class MessageString
    {
        public const string Deleted = "Record Deleted Successfully.";
        public const string Updated = "Record Updated Successfully.";
        public const string Created = "Record Insert Successfully.";
        public const string Success = "Operation Completed Successfully.";
        public const string ServerError = "Internal Server Error Please Contact Adminstrator.";
        public const string LoginError = "Invalid Credentials";
        public const string InvalidLogin = "Invalid login attempt.";
        public const string NotFound = "Record Not Found";
        public const string CreateError = "Error While Creating Record";
        public const string AlreadyExist = "Record Already Exist!";
        public const string DeleteError = "Error While Deleting Record";
        public const string ValidationError = "Please provide all fields!";
    }
    public static class OpStrings
    {
        public const string StartsWith = "StartsWith";
        public const string EndsWith = "EndsWith";
        public const string Contains = "Contains";
        public const string Equal = "Equals";
    }
    public static class ApplicationRole
    {
        public const string Guest = "Guest";
        public const string RegisterUser = "User";
        public const string Admin = "Admin";
    }
}
```

### `Core/Contants/Alert.cs` (verbatim — note namespace `Core.Contants`)

```csharp
namespace Core.Contants
{
    public class Alert
    {
        public const string TempDataKey = "TempDataAlerts";

        public string AlertStyle { get; set; }
        public string Message { get; set; }
        public bool Dismissable { get; set; }
    }

    public static class AlertStyles
    {
        public const string Success = "success";
        public const string Information = "info";
        public const string Warning = "warning";
        public const string Danger = "danger";
    }
}
```

### `Core/Utils/MappingRegister.cs` (skeleton)

```csharp
using AutoMapper;
using Core.Data.DTO;
using Core.Data.Entities;

namespace Core.Utils
{
    public class MappingRegister
    {
        public static MapperConfiguration RegisterMaps()
        {
            var mappingConfig = new MapperConfiguration(config =>
            {
                // config.CreateMap<Role, RoleVM>().ReverseMap();
                // config.CreateMap<User, UserVM>().ReverseMap();
                // config.CreateMap<{Entity}, {Entity}VM>().ReverseMap();
            });
            return mappingConfig;
        }
    }
}
```

### `Core/Utils/ServiceActivator.cs` (verbatim — namespace is `Core.Helper`)

Only needed if you port `LocalizationService` / `RazorPage<T>` (code that runs outside DI).

```csharp
using Microsoft.Extensions.DependencyInjection;

namespace Core.Helper
{
    public class ServiceActivator
    {
        internal static IServiceProvider _serviceProvider;

        // Configure ServiceActivator with full serviceProvider
        public static void Configure(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        // Create a scope where use this ServiceActivator
        public static IServiceScope GetScope(IServiceProvider serviceProvider = null)
        {
            var provider = serviceProvider ?? _serviceProvider;
            return provider?.GetRequiredService<IServiceScopeFactory>().CreateScope();
        }
    }
}
```

### `Core/Paging/IPagedList.cs` + `PagedList.cs`

`IRepositoryBase<T>` references `IPagedList<T>`, so copy both files from `Core/Paging/` in this repo as-is (they are self-contained, ~130 lines, no project dependencies).

---

## 3. Repository + Unit of Work — copy these

### `Repository/IRepository/IRepositoryBase.cs` (verbatim)

```csharp
using Core.Paging;
using System.Linq.Expressions;

namespace Repository.IRepository
{
    public interface IRepositoryBase<T> where T : class
    {
        int GetCount();
        Task<int> GetCountAsync();
        Task<IEnumerable<T>> GetAllPagedAsync(int limit, int offset);
        Task<IEnumerable<T>> GetAllPagedAsync(Expression<Func<T, bool>> condition, int limit, int offset);
        IEnumerable<T> GetAllPaged(int limit, int offset);
        T SoftDelete(T entity, string UserId);
        T Insert(T model);
        T Update(T model);
        void Delete(T model);
        IEnumerable<T> GetAll();
        T GetById(int? id);
        T GetById(Guid? id);
        IEnumerable<T> Get(Expression<Func<T, bool>> condition);
        IEnumerable<T> Get(Expression<Func<T, bool>> condition, int pageIndex, int pageSize, params Expression<Func<T, object>>[] navigationProperties);
        IEnumerable<T> GetAll(int pageIndex = 0, int pageSize = int.MaxValue);
        IPagedList<T> GetAllIPagedList(int pageIndex = 0, int pageSize = int.MaxValue);
        void InsertAll(IEnumerable<T> model);
        T GetFirst(Func<T, bool> condition);
        Task<T> GetFirstAsync(Expression<Func<T, bool>> condition, CancellationToken cancellationToken = default);
        void UpdateAll(IEnumerable<T> model);
        void DeleteAll(IEnumerable<T> model);
        //Async Method 
        Task<T> AddAsync(T entity);
        Task<T> FindAsync(Expression<Func<T, bool>> match);
        Task<ICollection<T>> FindAllAsync(Expression<Func<T, bool>> match);
        Task<IList<T>> GetAllIncludeAsync(params Expression<Func<T, object>>[] navigationProperties);
        Task<int> CountAsync();
        Task<int> CountAsync(Expression<Func<T, bool>> condition);
        Task<ICollection<T>> PaggedListAsync(int? pageSize, int? page, params Expression<Func<T, object>>[] navigationProperties);
        Task<ICollection<T>> GetAllAsync();
        Task<T> GetSingleIncludeAsync(Expression<Func<T, bool>> where, params Expression<Func<T, object>>[] navigationProperties);
    }
}
```

### `Repository/Repository/RepositoryBase.cs` (verbatim)

```csharp
using Core.Data.DataContext;
using Core.Paging;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Repository.IRepository;
using System.Collections.Generic;
using System.Data;
using System.Linq.Expressions;

namespace Repository.Repository
{
    public class RepositoryBase<T> : IRepositoryBase<T> where T : class
    {
        protected readonly ApplicationDbContext _context;
        internal DbSet<T> dbSet;
        protected readonly IDbConnection _connection;

        public RepositoryBase(ApplicationDbContext context) { _context = context; this.dbSet = _context.Set<T>(); _connection = context.Database.GetDbConnection(); }

        // ⚠️ G6: assumes table name tbl{EntityName}
        public virtual IEnumerable<T> GetAllPaged(int limit, int offset)
        {
            var query = $"SELECT * FROM tbl{dbSet.EntityType.Name.Split('.').Last()} ORDER BY Id DESC OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY";
            var results = _connection.Query<T>(query, new { Limit = limit, Offset = offset });
            return results;
        }

        public async Task<IEnumerable<T>> GetAllPagedAsync(int limit, int offset)
        {
            var query = $"SELECT * FROM tbl{dbSet.EntityType.Name.Split('.').Last()} ORDER BY Id DESC OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY";
            var results = await _connection.QueryAsync<T>(query, new { Limit = limit, Offset = offset });
            return results;
        }
        // ⚠️ G5: value is interpolated into SQL
        public async Task<IEnumerable<T>> GetAllPagedAsync(Expression<Func<T, bool>> condition, int limit, int offset)
        {
            var filter = ConvertExpressionToSql(condition);
            _ = offset == 0 ? offset : offset--;
            var query = $"SELECT * FROM tbl{dbSet.EntityType.Name.Split('.').Last()} WHERE 1=1 AND {filter} ORDER BY Id DESC OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY";
            var results = await _connection.QueryAsync<T>(query, new { Limit = limit, Offset = offset });
            return results;
        }
        private string ConvertExpressionToSql(Expression<Func<T, bool>> expression)
        {
            if (expression == null)
            {
                return string.Empty;
            }

            var body = expression.Body as BinaryExpression;
            if (body == null)
            {
                throw new NotSupportedException("Only binary expressions are supported.");
            }

            var left = body.Left as MemberExpression;
            var right = body.Right as ConstantExpression;

            if (left == null || right == null)
            {
                throw new NotSupportedException("Only member and constant expressions are supported.");
            }

            var propertyName = left.Member.Name;
            var value = right.Value;

            return $"{propertyName} = '{value}'";
        }

        public void Delete(T model)
        {
            _context.Set<T>().Remove(model);
        }
        public T SoftDelete(T entity, string contextUser)
        {
            if (entity == null)
            {
                throw new ArgumentNullException($"{nameof(entity)} entity must not be null");
            }

            try
            {
                dbSet.Attach(entity);
                _context.Entry(entity).State = EntityState.Modified;
                if (entity.GetType().GetProperty("DeletedOn") != null)
                {
                    entity.GetType().GetProperty("DeletedOn").SetValue(entity, DateTime.Now);
                    _context.Entry(entity).Property("DeletedOn").IsModified = true;
                }
                if (entity.GetType().GetProperty("IsActive") != null)
                {
                    entity.GetType().GetProperty("IsActive").SetValue(entity, false);
                    _context.Entry(entity).Property("IsActive").IsModified = true;
                }
                if (entity.GetType().GetProperty("DeletedBy") != null)
                {
                    entity.GetType().GetProperty("DeletedBy").SetValue(entity, contextUser);
                    _context.Entry(entity).Property("DeletedBy").IsModified = true;
                }
                return entity;
            }
            catch (Exception ex)
            {
                throw new Exception($"{nameof(entity)}" + ex.Message);
            }
        }
        // ⚠️ G4: returns IEnumerable — further LINQ runs in memory
        public IEnumerable<T> Get(Expression<Func<T, bool>> condition)
        {
            return _context.Set<T>().AsNoTracking().Where(condition);
        }
        public IEnumerable<T> Get(Expression<Func<T, bool>> condition, int pageIndex, int pageSize, params Expression<Func<T, object>>[] navigationProperties)
        {
            if (pageIndex <= 0)
                pageIndex = 1;
            
            IQueryable<T> query = _context.Set<T>().AsNoTracking();
            if (navigationProperties != null)
            {
                foreach (Expression<Func<T, object>> navigationProperty in navigationProperties)
                {
                    query = query.Include<T, object>(navigationProperty);
                }
            }

            return query.Where(condition).OrderByDescending(e => EF.Property<object>(e, "Id")).Skip((pageIndex - 1) * pageSize).Take(pageSize);
        }

        // ⚠️ G3: Func, not Expression — evaluated client-side
        public T GetFirst(Func<T, bool> condition)
        {
            return _context.Set<T>().AsNoTracking().FirstOrDefault(condition);
        }
        public async Task<T> GetFirstAsync(Expression<Func<T, bool> > condition,CancellationToken cancellationToken = default)
        {
            return await _context.Set<T>().AsNoTracking().FirstOrDefaultAsync(condition,cancellationToken);
        }

        public IEnumerable<T> GetAll()
        {
            return _context.Set<T>().AsNoTracking();
        }
        public int GetCount()
        {
            return _context.Set<T>().Count();
        }
        public async Task<int> GetCountAsync()
        {
            return await _context.Set<T>().CountAsync();
        }

        public IEnumerable<T> GetAll(int pageIndex = 0, int pageSize = int.MaxValue)
        {
            var query = _context.Set<T>().AsNoTracking();
            return new PagedList<T>(query.ToList(), pageIndex, pageSize);
        }

        public IPagedList<T> GetAllIPagedList(int pageIndex = 0, int pageSize = int.MaxValue)
        {
            var query = _context.Set<T>().AsNoTracking().ToList();
            return new PagedList<T>(query, pageIndex, pageSize);
        }

        public T GetById(int? id)
        {
            return _context.Set<T>().Find(id);
        }

        public T GetById(Guid? id)
        {
            return _context.Set<T>().Find(id);
        }

        public T Insert(T model)
        {
            var result = _context.Set<T>().Add(model);
            return result.Entity;
        }
        public async Task<T> AddAsync(T entity)
        {
            if (entity == null)
            {
                throw new ArgumentNullException($"{nameof(AddAsync)} entity must not be null");
            }

            try
            {
                await _context.AddAsync(entity);
                return entity;
            }
            catch (Exception ex)
            {
                throw new Exception($"{nameof(entity)} " + ex.Message);
            }
        }

        public void InsertAll(IEnumerable<T> model)
        {
            _context.Set<T>().AddRange(model);
        }

        // ⚠️ G7: calls SaveChanges itself
        public void UpdateAll(IEnumerable<T> model)
        {
            if (model.Count() > 0) { _context.Set<T>().UpdateRange(model); }
            _context.SaveChanges();

            if (model.Count() > 0)
            {
                _context.Set<T>().UpdateRange(model);
            }
        }

        public T Update(T model)
        {
            var result = _context.Set<T>().Update(model);
            return result.Entity;
        }

        public void DeleteAll(IEnumerable<T> model)
        {
            if (model.Count() > 0) { _context.Set<T>().RemoveRange(model); }
        }
        //Async Methods
        public async Task<int> CountAsync()
        {
            return await _context.Set<T>().CountAsync();
        }
        public async Task<int> CountAsync(Expression<Func<T, bool>> condition)
        {
            return await _context.Set<T>().Where(condition).CountAsync();
        }
        public async Task<ICollection<T>> FindAllAsync(Expression<Func<T, bool>> match)
        {
            return await _context.Set<T>().Where(match).ToListAsync();
        }

        public async Task<T> FindAsync(Expression<Func<T, bool>> match)
        {
            return await _context.Set<T>().SingleOrDefaultAsync(match);
        }
        public async Task<ICollection<T>> GetAllAsync()
        {
            return await _context.Set<T>().ToListAsync();
        }
        public async Task<IList<T>> GetAllIncludeAsync(params Expression<Func<T, object>>[] navigationProperties)
        {
            IQueryable<T> dbQuery = _context.Set<T>();

            //Apply eager loading
            foreach (Expression<Func<T, object>> navigationProperty in navigationProperties)
                dbQuery = dbQuery.Include<T, object>(navigationProperty);
            return await dbQuery.AsNoTracking().ToListAsync();
        }
        public async Task<T> GetByIdAsync(int? id)
        {
            return await _context.Set<T>().FindAsync(id);
        }
        public async Task<T> GetSingleIncludeAsync(Expression<Func<T, bool>> where, params Expression<Func<T, object>>[] navigationProperties)
        {
            T item = null;
            IQueryable<T> dbQuery = _context.Set<T>();

            //Apply eager loading
            foreach (Expression<Func<T, object>> navigationProperty in navigationProperties)
                dbQuery = dbQuery.Include<T, object>(navigationProperty);

            item = await dbQuery
                .AsNoTracking() //Don't track any changes for the selected item
                .SingleOrDefaultAsync(where); //Apply where clause
            return item;

        }
        public async Task<ICollection<T>> PaggedListAsync(int? pageSize, int? page, params Expression<Func<T, object>>[] navigationProperties)
        {
            IQueryable<T> query = _context.Set<T>();

            //Apply eager loadingf
            foreach (Expression<Func<T, object>> navigationProperty in navigationProperties)
                query = query.Include<T, object>(navigationProperty);

            if (page != null && pageSize != null)
            {
                query = query.Skip((page.Value - 1) * pageSize.Value).Take(pageSize.Value);
            }

            return await query.ToListAsync();
        }
    }
}
```

> The only change from the repo file is the `⚠️` comments and removal of two commented-out lines inside `Update`.

### `UnitofWork/IUnitOfWork.cs` (skeleton)

```csharp
using Repository.IRepository;

namespace UnitofWork
{
    public interface IUnitOfWork : IDisposable
    {
        Task<int> CompleteAsync();
        int Complete();
        void Rollback();
        IRepositoryBase<object> RepositoryBase { get; }

        // I{Entity}Repository {Entity}Repository { get; }
    }
}
```

### `UnitofWork/UnitOfWork.cs` (skeleton)

```csharp
using Core.Data.DataContext;
using Repository.IRepository;
using Repository.Repository;

namespace UnitofWork
{
    public class UnitOfWork(ApplicationDbContext _db) : IUnitOfWork, IDisposable
    {
        public IRepositoryBase<object> _repositoryBase;
        // private I{Entity}Repository _{entity}Repository;

        public IRepositoryBase<object> RepositoryBase => _repositoryBase ??= new RepositoryBase<object>(_db);
        // public I{Entity}Repository {Entity}Repository => _{entity}Repository ??= new {Entity}Repository(_db);

        public async Task<int> CompleteAsync() => await _db.SaveChangesAsync();
        public int Complete() => _db.SaveChanges();
        public void Rollback()
        {
            _db.ChangeTracker.Entries().ToList().ForEach(x => x.Reload());
        }
        public void Dispose()
        {
            _db.Dispose();
        }
    }
}
```

> ⚠️ `RepositoryBase<object>` wraps `_context.Set<object>()`. `object` isn't an entity type, so any query/insert through it fails at runtime. It is declared in the repo but not usable as a generic repository. See G8.

---

## 4. Web host — startup templates

### `appsettings.json` (template — placeholders only)

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Debug",
      "System": "Information",
      "Microsoft": "Information"
    }
  },
  "Serilog": {
    "Using": [ "Serilog.Sinks.Console" ],
    "MinimumLevel": "Debug",
    "WriteTo": [ { "Name": "Console" } ]
  },
  "AllowedHosts": "*",
  "ConnectionStrings": {
    "DefaultConnection": "Server=<server>;Database=<db>;User Id=<user>;Password=<password>;MultipleActiveResultSets=True;TrustServerCertificate=True"
  },
  "SiteUrl": "https://localhost:<port>",
  "DefaultPass": "<default-user-password>"
}
```

> `SiteUrl` is read with `!` in `DependencyRegister` and `DefaultPass` by `DefaultString.Password` — keep both keys. Keep real values in `appsettings*.json` or environment variables (e.g. `ConnectionStrings__DefaultConnection`).

### `Infrastructure/IdentityRegister.cs` (verbatim)

```csharp
using Core.Data.DataContext;
using Core.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MyApp.Infrastructure
{
    public class IdentityRegister
    {
        public IdentityRegister(WebApplicationBuilder applicationBuilder)
        {
            ConfigurationManager configuration = applicationBuilder.Configuration;
            IServiceCollection services = applicationBuilder.Services;
            services.AddDbContext<ApplicationDbContext>(options =>
               options.UseSqlServer(
                   configuration.GetConnectionString("DefaultConnection"),
                   sqlServerOptionsAction: sql =>
                   {
                       sql.EnableRetryOnFailure(
                           maxRetryCount: 10,
                           maxRetryDelay: TimeSpan.FromSeconds(2),
                           errorNumbersToAdd: null
                           );
                   }));
            services.AddIdentity<User, Role>(options => options.SignIn.RequireConfirmedAccount = false)
                .AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders().AddRoles<Role>();
            services.Configure<IdentityOptions>(options =>
            {
                // Password settings.  
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = true;
                options.Password.RequiredLength = 5;
                options.Password.RequiredUniqueChars = 1;

                // Lockout settings.  
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.AllowedForNewUsers = true;

                // User settings.  
                options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@!";
                options.User.RequireUniqueEmail = true;
            });
        }
    }
}
```

### `Infrastructure/DependencyRegister.cs` (skeleton)

```csharp
using AutoMapper;
using Core.Utils;
using Repository.IRepository;
using Repository.Repository;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Service.IServices;
using Service.Services;
using UnitofWork;

namespace MyApp.Infrastructure
{
    public class DependencyRegister
    {
        public DependencyRegister(WebApplicationBuilder applicationBuilder)
        {
            ConfigurationManager configuration = applicationBuilder.Configuration;
            IServiceCollection services = applicationBuilder.Services;
            Config.config = configuration;
            if (applicationBuilder.Environment.IsDevelopment())
                Config.env = Environments.Development;
            else
                Config.env = Environments.Production;
            Config.url = configuration.GetSection("SiteUrl").Value!;

            #region Auto_Mapper
            IMapper mapper = MappingRegister.RegisterMaps().CreateMapper();
            services.AddSingleton(mapper);
            services.AddAutoMapper(AppDomain.CurrentDomain.GetAssemblies());
            #endregion

            #region ErrorHandling
            services.AddProblemDetails();
            services.AddRouting(options => options.LowercaseUrls = true);
            #endregion

            #region Logs
            var levelSwitch = new LoggingLevelSwitch();
            levelSwitch.MinimumLevel = LogEventLevel.Information;
            services.AddLogging(builder =>
            {
                builder.AddConfiguration(configuration.GetSection("Serilog"))
                  .AddSerilog(new LoggerConfiguration().MinimumLevel.ControlledBy(levelSwitch).WriteTo.File($"logs\\logs-{DateTime.Now.ToString("D")}.log").CreateLogger())
                  .AddConsole();
                builder.AddDebug();
            });
            #endregion

            #region Jobs
            // services.AddHostedService<MyBackgroundWorker>();
            #endregion

            #region Repository
            // services.AddScoped<I{Entity}Repository, {Entity}Repository>();
            #endregion

            #region Services
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddSession();
            services.AddScoped<ResultModel>();
            // services.AddScoped<I{Feature}Service, {Feature}Service>();
            #endregion
        }
    }
}
```

### `Infrastructure/RoutingRegister.cs` (skeleton)

```csharp
namespace MyApp.Infrastructure
{
     public class RoutingRegister
    {
        public  void RegisterRoutes(WebApplication app)
        {
            app.UseEndpoints(routes =>
            {
                routes.MapControllerRoute(name: "default", pattern: "{controller=Account}/{action=Login}");
                routes.MapControllerRoute(name: "AdminDashboard", pattern: "admin-dashboard", defaults: new { controller = "Dashboard", action = "Index" });
                routes.MapControllerRoute(name: "Login", pattern: "login", defaults: new { controller = "Account", action = "Login" });
            });
        }
    }
}
```

> The default route has **no `{id?}` segment** — ids travel as query strings (`~/X/Edit?id=5`, `./Delete?id=5`).

### `Program.cs` (skeleton)

```csharp
using MyApp.Infrastructure;
using Core.Constants;
using Core.Helper;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
new IdentityRegister(builder);

builder.Services.AddDistributedMemoryCache(); // In-memory session cache
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});
builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();
new DependencyRegister(builder);

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error/NotFound");   // ⚠️ G10: create ErrorController.NotFound
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseStatusCodePagesWithReExecute("/Error/NotFound", "?statusCode={0}");

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

RoutingRegister Routing = new RoutingRegister();
Routing.RegisterRoutes(app);
// app.UseGloablCustomMiddleware();   // ⚠️ G11: anything after UseEndpoints only sees unmatched requests

ServiceActivator.Configure(app.Services);
SiteUrl.FilePath = app.Environment.ContentRootPath;   // SiteUrl lives in StringConstant.cs
app.Run();
```

Removed from the original: commented-out external login/mail/caching blocks, and an unused `ApplicationDbContext context = new ApplicationDbContext();`.

### `Extensions/ControllerExtensions.cs` (verbatim, minus an unused `OfficeOpenXml` using and the tab helper)

```csharp
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Core.Contants;

namespace MyApp.Extensions
{
    public static class ControllerExtensions
    {
        public static void Success(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Success, message, dismissable);
        }

        public static void Information(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Information, message, dismissable);
        }

        public static void Warning(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Warning, message, dismissable);
        }

        public static void Danger(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Danger, message, dismissable);
        }

        private static void AddAlert(this Controller controller, string alertStyle, string message, bool dismissable)
        {
            var alerts = controller.TempData.DeserializeAlerts(Alert.TempDataKey);

            alerts.Add(new Alert
            {
                AlertStyle = alertStyle,
                Message = message,
                Dismissable = dismissable
            });

            controller.TempData.SerializeAlerts(Alert.TempDataKey, alerts);
        }

        public static void SerializeAlerts(this ITempDataDictionary tempData, string alertKeyName, List<Alert> alerts)
        {
            tempData[alertKeyName] = JsonConvert.SerializeObject(alerts);
        }

        public static List<Alert> DeserializeAlerts(this ITempDataDictionary tempData, string alertKeyName)
        {
            var alerts = new List<Alert>();
            if (tempData.ContainsKey(alertKeyName))
            {
                alerts = JsonConvert.DeserializeObject<List<Alert>>(tempData[alertKeyName].ToString());
            }
            return alerts;
        }
    }
}
```

### `Views/Shared/_Alerts.cshtml` (verbatim, commented block removed)

```cshtml
@using MyApp.Extensions
@using Core.Contants

@{
    var alerts = TempData.DeserializeAlerts(Alert.TempDataKey);

    foreach (var alert in alerts)
    {
        <div class="alert alert-@alert.AlertStyle d-flex align-items-center alert-dismissible fade show" role="alert">
            <svg class="bi flex-shrink-0 me-2" width="24" height="24">
                <use xlink:href="#@alert.AlertStyle"></use>
            </svg>
            <div>@Html.Raw(alert.Message)</div>
            @if (alert.Dismissable)
            {
                <button type="button" class="btn-close" data-bs-dismiss="alert" aria-label="Close"></button>
            }
        </div>
    }
}
```

### `Controllers/BaseController.cs` (verbatim `DataTable()` part)

```csharp
using MyApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace MyApp.Controllers
{
    public class BaseController : Controller
    {
        protected DataTableModel DataTable()
        {
            var model = new DataTableModel();
            model.Draw = HttpContext.Request.Form["draw"].FirstOrDefault();
            var start = Request.Form["start"].FirstOrDefault();
            var length = Request.Form["length"].FirstOrDefault();
            var sortColumn = Request.Form["order[0][column]"].FirstOrDefault();
            var sortColumnDirection = Request.Form["order[0][dir]"].FirstOrDefault();
            model.PageSize = length != "-1" ? Convert.ToInt32(length) : 100000;
            int skip = start != null ? Convert.ToInt32(start) : 0;
            if (skip > 0) { model.PageIndex = skip / model.PageSize; }

            return model;
        }
    }
}
```

`Models/DataTableModel.cs`:

```csharp
namespace MyApp.Models
{
    public class DataTableModel
    {
        public int PageSize { get; set; }
        public string Draw { get; set; }
        public int PageIndex { get; internal set; }
    }
}
```

> The repo's `BaseController` also has `PrepareLocalizedModels<T>(ILanguageService …)`; bring it over only with the Language/Localization feature.

### Login claims (from `AccountController.Login`)

Controllers read the current user id with `User.Claims.FirstOrDefault()!.Value`. That works only because login re-signs-in with `NameIdentifier` as the **first** claim:

```csharp
var result = await _signInManager.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: false);
if (result.Succeeded)
{
    var claims = new List<Claim>
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id),
        new Claim(ClaimTypes.Name, user.UserName!),
        new Claim(ClaimTypes.Role, (await _userManager.GetRolesAsync(user)).FirstOrDefault() ?? "User")
    };
    var claimsIdentity = new ClaimsIdentity(claims, "Identity.Application");
    var claimsPrincipal = new ClaimsPrincipal(claimsIdentity);
    await HttpContext.SignInAsync("Identity.Application", claimsPrincipal);
    // redirect…
}
```

### `Views/_ViewImports.cshtml` / `_ViewStart.cshtml`

```cshtml
@using MyApp
@using MyApp.Models
@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers
```

```cshtml
@{
    Layout = "_Layout";
}
```

> The repo's `_ViewImports` also has `@inherits BodyProject.Infrastructure.RazorPage<TModel>` (localized `T("…")` helper). Add it only if you port `RazorPage.cs` + `LocalizationService`.

---

## 5. Worked example — add a `Supplier` feature end-to-end

Modelled on the `PettyCash` vertical (`Core/Data/Entities/PettyCash.cs` → `Controllers/PettyCashController.cs`), with the `Member` convention of setting `UserId` before writes.

| # | File | Action |
|---|---|---|
| 1 | `Core/Data/Entities/Supplier.cs` | new entity |
| 2 | `Core/Data/DataContext/ApplicationDBContext.cs` | `DbSet` + `ToTable` |
| 3 | `Core/Migrations/` | `dotnet ef migrations add` |
| 4 | `Core/Data/DTO/SupplierVM.cs` | new VM |
| 5 | `Core/Utils/MappingRegister.cs` | add map |
| 6 | `Repository/IRepository/ISupplierRepository.cs` + `Repository/Repository/SupplierRepository.cs` | new |
| 7 | `UnitofWork/IUnitOfWork.cs` + `UnitOfWork.cs` | add property |
| 8 | `Service/IServices/ISupplierService.cs` + `Service/Services/SupplierService.cs` | new |
| 9 | `MyApp/Infrastructure/DependencyRegister.cs` | register repo + service |
| 10 | `MyApp/Controllers/SupplierController.cs` | new |
| 11 | `MyApp/Views/Supplier/Index.cshtml`, `_CreateOrUpdate.cshtml` | new |
| 12 | `MyApp/Views/Shared/_Navigation.cshtml` | menu links |

### 5.1 Entity

```csharp
using Core.Data.Common;

namespace Core.Data.Entities
{
    public class Supplier : HasIdDate
    {
        public string? Name { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Address { get; set; }
    }
}
```

### 5.2 DbContext

```csharp
public DbSet<Supplier> Supplier { get; set; }
// in OnModelCreating, after base.OnModelCreating(builder):
builder.Entity<Supplier>().ToTable($"tbl{nameof(Supplier)}");
```

### 5.3 Migration (migrations live in `Core`)

```bash
dotnet tool install --global dotnet-ef --version 8.0.8   # once
dotnet ef migrations add AddSupplier --project Core --startup-project MyApp
dotnet ef database update            --project Core --startup-project MyApp
```

### 5.4 View model

```csharp
namespace Core.Data.DTO
{
    public class SupplierVM
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Address { get; set; }
        public bool IsActive { get; set; }
    }
}
```

### 5.5 Mapping

```csharp
config.CreateMap<Supplier, SupplierVM>().ReverseMap();
```

### 5.6 Repository

```csharp
using Core.Data.Entities;

namespace Repository.IRepository
{
    public interface ISupplierRepository : IRepositoryBase<Supplier>
    {
    }
}
```

```csharp
using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class SupplierRepository(ApplicationDbContext context) : RepositoryBase<Supplier>(context), ISupplierRepository
    {
    }
}
```

### 5.7 Unit of Work

```csharp
// IUnitOfWork
ISupplierRepository SupplierRepository { get; }

// UnitOfWork
private ISupplierRepository _supplierRepository;
public ISupplierRepository SupplierRepository => _supplierRepository ??= new SupplierRepository(_db);
```

### 5.8 Service

```csharp
using Core.Data.DTO;
using Core.Utils;

namespace Service.IServices
{
    public interface ISupplierService
    {
        string UserId { get; set; }
        ResultModel Get();
        ResultModel Get(int id);
        Task<ResultModel> Get(int pageIndex, int pageSize, FilterVM? model);
        Task<ResultModel> CreateOrUpdate(SupplierVM model);
        Task<ResultModel> Delete(int id);
    }
}
```

```csharp
using AutoMapper;
using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.Extensions.Logging;
using Service.IServices;
using System.Linq.Expressions;
using UnitofWork;

namespace Service.Services
{
    public class SupplierService(IMapper mapper, IUnitOfWork unitOfWork, ILogger<Supplier> logger) : ISupplierService
    {
        public string UserId { get; set; }
        private readonly ResultModel _resultModel = new();
        private readonly IMapper _mapper = mapper;
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<Supplier> _logger = logger;

        public async Task<ResultModel> CreateOrUpdate(SupplierVM model)
        {
            try
            {
                var data = _mapper.Map<Supplier>(model);
                if (model.Id == 0)
                {
                    data.CreatedOn = DateTime.Now;
                    data.CreatedBy = UserId;
                    data.IsActive = true;
                    _unitOfWork.SupplierRepository.Insert(data);
                }
                else
                {
                    var exist = _unitOfWork.SupplierRepository.GetFirst(x => x.Id == model.Id);
                    if (exist != null)
                    {
                        exist.UpdatedOn = DateTime.Now;
                        exist.UpdatedBy = UserId;
                        exist.Name = model.Name;
                        exist.PhoneNumber = model.PhoneNumber;
                        exist.Address = model.Address;
                        exist.IsActive = model.IsActive;
                        _unitOfWork.SupplierRepository.Update(exist);
                    }
                }

                int record = await _unitOfWork.CompleteAsync();
                _resultModel.Success = record > 0;
                _resultModel.Message = record > 0 ? MessageString.Success : MessageString.CreateError;
                _resultModel.Data = data;
            }
            catch (Exception ex)
            {
                _logger.LogError(LogString.Error, ex);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> Delete(int id)
        {
            try
            {
                var result = _unitOfWork.SupplierRepository.GetFirst(x => x.Id == id);
                if (result == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                _unitOfWork.SupplierRepository.SoftDelete(result, UserId);
                int record = await _unitOfWork.CompleteAsync();
                _resultModel.Success = record > 0;
                _resultModel.Message = record > 0 ? MessageString.Success : MessageString.DeleteError;
            }
            catch (Exception ex)
            {
                _logger.LogError(LogString.Error, ex);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public ResultModel Get()
        {
            try
            {
                _resultModel.Data = _mapper.Map<List<SupplierVM>>(_unitOfWork.SupplierRepository.Get(x => x.DeletedOn == null).ToList());
                _resultModel.Success = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(LogString.Error, ex);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public ResultModel Get(int id)
        {
            try
            {
                var result = _unitOfWork.SupplierRepository.GetById(id);
                if (result == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                _resultModel.Success = true;
                _resultModel.Data = _mapper.Map<SupplierVM>(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(LogString.Error, ex);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> Get(int pageIndex, int pageSize, FilterVM? model)
        {
            try
            {
                Expression<Func<Supplier, bool>> predicate = x => x.DeletedOn == null;
                if (!string.IsNullOrEmpty(model?.SearchBy))
                    predicate = BaseUtil.AddSearchCriteria<Supplier>(model, predicate);

                var list = _unitOfWork.SupplierRepository.Get(predicate, pageIndex, pageSize);
                _resultModel.Data = new ListModel<SupplierVM>(
                    _mapper.Map<IEnumerable<SupplierVM>>(list),
                    await _unitOfWork.SupplierRepository.CountAsync(predicate)
                );
                _resultModel.Success = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(LogString.Error, ex);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }
    }
}
```

### 5.9 DI registration

```csharp
// #region Repository
services.AddScoped<ISupplierRepository, SupplierRepository>();
// #region Services
services.AddScoped<ISupplierService, SupplierService>();
```

### 5.10 Controller

```csharp
using MyApp.Extensions;
using Core.Data.DTO;
using Core.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;

namespace MyApp.Controllers
{
    [Authorize]
    public class SupplierController(ISupplierService supplierService) : BaseController
    {
        private readonly ISupplierService _supplierService = supplierService;

        public async Task<IActionResult> Index(int pageIndex = 1, int pageSize = 10, string? search = null)
        {
            var filter = new FilterVM { SearchBy = search };
            if (!string.IsNullOrEmpty(search))
            {
                var searchParams = new List<SearchParams>
                {
                    new SearchParams { Key = "Name", Value = search, Op = "Contains" }
                };
                filter.SearchBy = Newtonsoft.Json.JsonConvert.SerializeObject(searchParams);
            }

            ListModel<SupplierVM> data = new([], 0);
            var result = await _supplierService.Get(pageIndex, pageSize, filter);
            if (result.Success)
                data = result.Data as ListModel<SupplierVM>;
            ViewData["pageIndex"] = pageIndex;
            ViewBag.Search = search;
            ViewBag.PageSize = pageSize;
            return View(data);
        }

        public IActionResult Create()
        {
            return View("_CreateOrUpdate", new SupplierVM { IsActive = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SupplierVM model)
        {
            _supplierService.UserId = User.Claims.FirstOrDefault()!.Value;
            if (!ModelState.IsValid)
            {
                this.Warning(string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)));
                return View("_CreateOrUpdate", model);
            }
            var result = await _supplierService.CreateOrUpdate(model);
            if (result.Success)
            {
                this.Success(result.Message!);
                return RedirectToAction(nameof(Index));
            }
            this.Danger(result.Message!);
            return View("_CreateOrUpdate", model);
        }

        public IActionResult Edit(int id)
        {
            var result = _supplierService.Get(id);
            if (result.Success)
                return View("_CreateOrUpdate", result.Data as SupplierVM);
            this.Danger(result.Message!);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, SupplierVM model)
        {
            _supplierService.UserId = User.Claims.FirstOrDefault()!.Value;
            if (!ModelState.IsValid)
            {
                this.Warning(string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)));
                return View("_CreateOrUpdate", model);
            }
            var result = await _supplierService.CreateOrUpdate(model);
            if (result.Success)
            {
                this.Success(result.Message!);
                return RedirectToAction(nameof(Index));
            }
            this.Danger(result.Message!);
            return View("_CreateOrUpdate", model);
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            _supplierService.UserId = User.Claims.FirstOrDefault()!.Value;
            return Ok(await _supplierService.Delete(id));
        }
    }
}
```

### 5.11 Views

`Views/Supplier/_CreateOrUpdate.cshtml`

```cshtml
@using Core.Data.DTO
@model SupplierVM

<div class="pc-content">
    @{ Html.RenderPartial("_Breadcrumb"); }
    @{ Html.RenderPartial("_Alerts"); }

    <div class="row">
        <div class="col-md-8 mx-auto">
            <div class="card">
                <div class="card-header">
                    <h5>@(Model.Id == 0 ? "Create Supplier" : "Update Supplier")</h5>
                </div>
                <div class="card-body">
                    <form method="post" action="~/@(Model.Id == 0 ? "Supplier/Create" : "Supplier/Edit")">
                        @Html.AntiForgeryToken()
                        <input type="hidden" asp-for="Id" />

                        <div class="mb-3">
                            <label class="form-label fw-medium">Name<code> *</code></label>
                            <input class="form-control" asp-for="Name" required>
                        </div>
                        <div class="mb-3">
                            <label class="form-label fw-medium">Phone</label>
                            <input class="form-control" asp-for="PhoneNumber">
                        </div>
                        <div class="mb-3">
                            <label class="form-label fw-medium">Address</label>
                            <textarea class="form-control" rows="3" asp-for="Address"></textarea>
                        </div>
                        <div class="form-check mb-3">
                            <input class="form-check-input" type="checkbox" asp-for="IsActive">
                            <label class="form-check-label" asp-for="IsActive">Active</label>
                        </div>

                        <div class="text-end mt-4">
                            <a href="~/Supplier/Index" class="btn btn-secondary me-2">Cancel</a>
                            <button type="submit" class="btn btn-primary">@(Model.Id == 0 ? "Create" : "Update")</button>
                        </div>
                    </form>
                </div>
            </div>
        </div>
    </div>
</div>
```

`Views/Supplier/Index.cshtml`

```cshtml
@using Core.Data.DTO
@using Core.Utils
@model ListModel<SupplierVM>

<div class="pc-content">
    @{ Html.RenderPartial("_Breadcrumb"); }
    @{ Html.RenderPartial("_Alerts"); }

    <div class="row">
        <div class="col-12">
            <div class="card table-card">
                <div class="card-header d-flex align-items-center justify-content-between py-3">
                    <h5 class="mb-0">Suppliers</h5>
                    <form method="get" class="d-flex">
                        <input type="text" name="search" value="@ViewBag.Search" class="form-control form-control-sm" placeholder="Search name..." />
                        <button type="submit" class="btn btn-sm btn-primary ms-2">Search</button>
                    </form>
                    <a href="~/Supplier/Create" class="btn btn-sm btn-link-primary">Add Supplier</a>
                </div>
                <div class="card-body pt-3">
                    <div class="table-responsive">
                        <table class="table table-hover">
                            <thead>
                                <tr><th>Name</th><th>Phone</th><th>Address</th><th>Action</th></tr>
                            </thead>
                            <tbody>
                                @if (Model?.List != null)
                                {
                                    foreach (var item in Model.List)
                                    {
                                        <tr id="@item.Id">
                                            <td>@item.Name</td>
                                            <td>@item.PhoneNumber</td>
                                            <td>@item.Address</td>
                                            <td>
                                                <a href="~/Supplier/Edit?id=@item.Id" class="avtar avtar-xs btn-link-secondary"><i class="ti ti-edit f-20"></i></a>
                                                <a class="avtar avtar-xs btn-link-secondary delete" data-id="@item.Id"><i class="ti ti-trash f-20"></i></a>
                                            </td>
                                        </tr>
                                    }
                                }
                            </tbody>
                        </table>
                    </div>
                </div>
            </div>
        </div>
    </div>
</div>

@section scripts{
    <script>
        $(".delete").on('click', function () {
            let id = $(this).attr('data-id');
            Swal.fire({
                title: 'Are you sure?',
                text: "You won't be able to revert this!",
                icon: 'warning',
                showCancelButton: true,
                confirmButtonText: 'Yes, delete it!',
                reverseButtons: true
            }).then((result) => {
                if (result.isConfirmed) {
                    $.ajax({
                        url: "./Delete?id=" + id,
                        type: "post",
                        success: function (result) {
                            if (result.success) {
                                $('#' + id).remove();
                                Swal.fire('Deleted!', result.message, 'success');
                            } else {
                                Swal.fire({ title: "Error", text: result.message, icon: "error" });
                            }
                        }
                    });
                }
            });
        });
    </script>
}
```

### 5.12 Navigation

Add to `Views/Shared/_Navigation.cshtml`, following the existing blocks:

```cshtml
<li class="pc-item"><a class="pc-link" href="~/Supplier/Index">View List</a></li>
<li class="pc-item"><a class="pc-link" href="~/Supplier/Create">Create New</a></li>
```

---

## 6. Checklist — before writing business logic

- [ ] 5 projects created; references flow `Core ← Repository ← UnitofWork ← Service ← MyApp` (and `MyApp → Core`)
- [ ] NuGet versions pinned per §1 (EF/Identity all on **8.0.8**)
- [ ] Connection string, `SiteUrl`, `DefaultPass` set (`appsettings*.json` or environment variables)
- [ ] `HasId`/`HasIdDate`, `User`, `Role`, `ApplicationDbContext` in place with `tbl*` table mapping
- [ ] Initial migration created **in `Core`** and applied
- [ ] `RepositoryBase<T>`, `IRepositoryBase<T>`, `IUnitOfWork`/`UnitOfWork`, `PagedList` copied
- [ ] `ResultModel`, `ListModel`, `FilterVM`, `PredicateBuilder`, `BaseUtil.AddSearchCriteria`, `MessageString` copied
- [ ] `MappingRegister` created and registered as singleton
- [ ] `IdentityRegister`, `DependencyRegister`, `RoutingRegister`, `Program.cs` wired
- [ ] `ControllerExtensions`, `_Alerts.cshtml`, `BaseController` in place
- [ ] `AccountController.Login` issues `NameIdentifier` as the first claim
- [ ] An `ErrorController` with `NotFound` action exists (target of exception handler)
- [ ] Admin user + role seeded (no seeding code exists in this repo — create manually or add your own)
- [ ] Decide on auth: per-controller `[Authorize]` (repo style) or a global fallback policy
- [ ] Layout/theme assets copied to `wwwroot` and `_Layout`/`_Navigation` adapted

---

## 7. Gotchas

| # | Gotcha | Why it bites | Evidence |
|---|---|---|---|
| G1 | **Every new repository needs 3 edits**: interface/class, `IUnitOfWork` property, `UnitOfWork` lazy field. DI registration of the repo alone does nothing for services | Services only use `_unitOfWork.XRepository` | `UnitOfWork.cs`, `DependencyRegister.cs` |
| G2 | **Every new service must be registered in `DependencyRegister`** — there is no assembly scanning | `IClassScheduleService` exists but isn't registered | `DependencyRegister.cs` |
| G3 | `GetFirst(Func<T,bool>)` is **client-side**: the whole table streams until a match | `Func` overload of `FirstOrDefault` on `IEnumerable` | `RepositoryBase.GetFirst` — prefer `GetFirstAsync(Expression)` on large tables |
| G4 | `Get(predicate)` returns `IEnumerable<T>`: chaining `.Sum()`, `.Count()`, `.Where()` happens **in memory** | Return type hides the `IQueryable` | `PettyCashService.GetCashOnHand` |
| G5 | `GetAllPagedAsync(condition, …)` builds SQL by string interpolation — **SQL injection** if the constant comes from user input; only `x.Prop == const` supported | `ConvertExpressionToSql` | `RepositoryBase.cs` |
| G6 | Dapper paging assumes table `tbl{EntityName}`; breaks if `ToTable` uses a different name | `Setting` → `tblSettings` | `ApplicationDBContext.cs` |
| G7 | `UpdateAll` calls `SaveChanges()` itself — it commits **everything pending** in the context, not just its batch | Breaks UoW atomicity | `RepositoryBase.UpdateAll` |
| G8 | Don't use `IUnitOfWork.RepositoryBase` — it is `RepositoryBase<object>` over `Set<object>()`, so its methods fail | `object` isn't in the EF model | `UnitOfWork.cs` |
| G9 | **Set `service.UserId` in every write action** (Create/Edit/Delete) or audit fields are null | It's a mutable property, not injected | Missing in `PettyCashController`; present in `MemberController` |
| G10 | `/Error/NotFound` is wired as exception + status-code handler, but there's no `ErrorController` in this repo — create one | The handler path itself has no endpoint | `Program.cs` |
| G11 | Middleware added after `RoutingRegister.RegisterRoutes(app)` (i.e. after `UseEndpoints`) only runs for **unmatched** requests | Endpoint middleware short-circuits | `LoggingMiddleware` placement in `Program.cs` |
| G12 | `User.Claims.FirstOrDefault()` = user id **only** because login puts `NameIdentifier` first; anonymous access throws (`!`) | Any controller without `[Authorize]` + this line = NRE | `AccountController.Login`, `MemberController` (no `[Authorize]`) |
| G13 | `Service` gets `BackgroundService` and `IFormFile` **transitively** from legacy `Microsoft.AspNetCore.Identity 2.2.0` (→ `DataProtection` → `Hosting.Abstractions 2.2.0`) and `Core` from `Http.Abstractions 2.2.0`. Removing them breaks compilation | Verified in `Service/obj/project.assets.json` | If you drop them, add `<FrameworkReference Include="Microsoft.AspNetCore.App" />` instead |
| G14 | One `_resultModel` field per service instance (scoped) → two calls in the same request return the **same object**; read `Data` before the next call | Shared mutable state | `PettyCashController.Index` reads `result.Data` before calling `GetCashOnHand` |
| G15 | Each view must render `_Alerts` itself (`_Layout` doesn't) or `this.Success/Danger` messages are never shown | Repo's `PettyCash` views omit it | `Views/Category/Index.cshtml` (has it) vs `Views/PettyCash/Index.cshtml` (doesn't) |
| G16 | Namespaces don't match folders: `Alert` → `Core.Contants`, constants → `Core.Constants`, `ServiceActivator` → `Core.Helper` | Wrong `using` = compile errors | `Core/Contants/*`, `Core/Utils/ServiceActivator.cs` |
| G17 | `ApplicationDbContext()` parameterless ctor reads static `Config.config` — only valid after `DependencyRegister` ran; never `new` it before `builder.Build()` | NRE on `Config.config` | `ApplicationDBContext.OnConfiguring` |
| G18 | `UnitOfWork.Dispose()` disposes the DI-owned `DbContext` | Using the context after disposing the UoW in the same scope throws | `UnitOfWork.cs` |
| G19 | The default route has no `{id?}` — use `?id=` query strings in links/AJAX | `Edit/5` won't bind `id` | `RoutingRegister.cs`, `Views/PettyCash/Index.cshtml` |
| G20 | AJAX `Delete` returns `Ok(ResultModel)` → JSON is **camelCase** (`result.success`, `result.message`) and has no anti-forgery token | System.Text.Json default naming | `PettyCashController.Delete` + view script |
| G21 | `ZKemkeeper` (COM) requires `PlatformTarget x86` on the web project; don't carry it over unless you need ZKTeco devices | 32-bit COM interop | `BodyProject.csproj` |
| G22 | AutoMapper is registered twice; the singleton from `MappingRegister` is the one that holds maps. Put **all** maps in `MappingRegister` — `Profile` classes are not used | `AddAutoMapper` finds no profiles | `DependencyRegister.cs` |
| G23 | Don't commit real secrets in `appsettings*.json` (this repo does) | — | `BodyProject/appsettings.json` |
