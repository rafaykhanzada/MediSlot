using MediSlot.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MediSlot.Tests.Infrastructure
{
    /// <summary>
    /// The whole MediSlot app, started in memory once per test run against its own throwaway SQL Server database.
    /// Startup (Program.cs) seeds roles, the admin and the Development demo data, so every module has realistic rows.
    /// The database is dropped at the end; set MEDISLOT_KEEP_TEST_DB=1 to keep it for inspection.
    /// The server comes from MEDISLOT_TEST_SQL if set, otherwise from MediSlot's own appsettings (database name replaced).
    /// </summary>
    public sealed class MediSlotApp : WebApplicationFactory<Program>, IAsyncLifetime
    {
        /// <summary>Password of every seeded account in the test database (the DefaultPass setting).</summary>
        public const string Password = "MediSlot2026";

        public string DatabaseName { get; }
        public string ConnectionString { get; }

        private int _dayOffset = 20;
        private int _serial;

        public MediSlotApp()
        {
            DatabaseName = $"MediSlot_Tests_{DateTime.Now:yyyyMMdd_HHmmss}";
            var server = Environment.GetEnvironmentVariable("MEDISLOT_TEST_SQL") ?? AppConnectionString();
            ConnectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = DatabaseName }.ConnectionString;

            // Environment variables beat appsettings, and Program.cs reads them while building.
            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
            Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", ConnectionString);
            Environment.SetEnvironmentVariable("DefaultPass", Password);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                // The minute-by-minute reminder worker would write notifications in the middle of tests; the
                // notification tests call SendDueRemindersAsync themselves instead.
                foreach (var d in services.Where(d => d.ImplementationType == typeof(ReminderWorker)).ToList())
                    services.Remove(d);
            });
        }

        public async Task InitializeAsync()
        {
            await using (var db = NewDbContext())
                await db.Database.MigrateAsync();
            _ = Services; // builds the host: Program.cs seeds roles, admin and demo data now
        }

        async Task IAsyncLifetime.DisposeAsync()
        {
            await base.DisposeAsync();
            if (Environment.GetEnvironmentVariable("MEDISLOT_KEEP_TEST_DB") == "1") return;
            SqlConnection.ClearAllPools();
            await using var db = NewDbContext();
            await db.Database.EnsureDeletedAsync();
        }

        public ApplicationDbContext NewDbContext() =>
            new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(ConnectionString).Options);

        public AsyncServiceScope Scope() => Services.CreateAsyncScope();

        /// <summary>A new clinic day (Mon–Sat) far enough ahead that no seeded appointment is on it; each call gets its own day.</summary>
        public DateTime NextTestDay()
        {
            while (true)
            {
                var day = DateTime.Today.AddDays(Interlocked.Increment(ref _dayOffset));
                if (ClinicHours.IsOpenDay(day)) return day;
            }
        }

        /// <summary>A number unique within the run (for CNICs, emails, names).</summary>
        public int NextSerial() => Interlocked.Increment(ref _serial);

        public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

        private static string AppConnectionString()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MediSlot.sln"))) dir = dir.Parent;
            if (dir == null) throw new InvalidOperationException("MediSlot.sln not found above the test output folder. Set MEDISLOT_TEST_SQL.");
            var web = Path.Combine(dir.FullName, "MediSlot");
            var config = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(web, "appsettings.json"), optional: true)
                .AddJsonFile(Path.Combine(web, "appsettings.Development.json"), optional: true)
                .Build();
            return config.GetConnectionString("DefaultConnection")
                   ?? throw new InvalidOperationException("No DefaultConnection in MediSlot/appsettings*.json. Set MEDISLOT_TEST_SQL.");
        }
    }

    [CollectionDefinition(Name)]
    public sealed class AppCollection : ICollectionFixture<MediSlotApp>
    {
        public const string Name = "MediSlot app";
    }
}
