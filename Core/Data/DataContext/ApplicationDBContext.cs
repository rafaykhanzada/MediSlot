using Core.Data.Entities;
using Core.Utils;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Reflection;

namespace Core.Data.DataContext
{
    public class ApplicationDbContext : IdentityDbContext<User, Role, string>
    {
        // ⚠️ G17: the parameterless ctor reads static Config.config — only valid after DependencyRegister ran.
        public ApplicationDbContext()
        { }
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        { }

        public DbSet<Role> Role { get; set; }
        public DbSet<User> User { get; set; }
        public DbSet<Patient> Patient { get; set; }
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
            builder.Entity<Patient>(e =>
            {
                e.ToTable($"tbl{nameof(Patient)}");
                e.HasIndex(x => x.MrNumber).IsUnique();
                e.HasIndex(x => x.Cnic).IsUnique().HasFilter("[DeletedOn] IS NULL");
                e.HasIndex(x => x.Phone);
                e.HasIndex(x => x.FullName);
            });
            // builder.Entity<{Entity}>().ToTable($"tbl{nameof({Entity})}");
        }
    }
}
