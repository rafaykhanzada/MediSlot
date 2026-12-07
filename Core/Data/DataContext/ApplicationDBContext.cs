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
        public DbSet<Specialization> Specialization { get; set; }
        public DbSet<Doctor> Doctor { get; set; }
        public DbSet<DoctorSpecialization> DoctorSpecialization { get; set; }
        public DbSet<DoctorSchedule> DoctorSchedule { get; set; }
        public DbSet<Appointment> Appointment { get; set; }
        public DbSet<AppointmentEvent> AppointmentEvent { get; set; }
        public DbSet<VisitRecord> VisitRecord { get; set; }
        public DbSet<VisitMedicine> VisitMedicine { get; set; }
        public DbSet<ServiceItem> ServiceItem { get; set; }
        public DbSet<Invoice> Invoice { get; set; }
        public DbSet<InvoiceItem> InvoiceItem { get; set; }
        public DbSet<Payment> Payment { get; set; }
        public DbSet<Notification> Notification { get; set; }
        public DbSet<NotificationRead> NotificationRead { get; set; }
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
            builder.Entity<Specialization>(e =>
            {
                e.ToTable($"tbl{nameof(Specialization)}");
                e.HasIndex(x => x.Name).IsUnique().HasFilter("[DeletedOn] IS NULL");
            });
            builder.Entity<Doctor>(e =>
            {
                e.ToTable($"tbl{nameof(Doctor)}");
                e.HasIndex(x => x.UserId).IsUnique().HasFilter("[UserId] IS NOT NULL");
            });
            builder.Entity<DoctorSpecialization>(e =>
            {
                e.ToTable($"tbl{nameof(DoctorSpecialization)}");
                e.HasKey(x => new { x.DoctorId, x.SpecializationId });
                e.HasOne(x => x.Doctor).WithMany(d => d.Specializations).HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.Specialization).WithMany(s => s.Doctors).HasForeignKey(x => x.SpecializationId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<DoctorSchedule>(e =>
            {
                e.ToTable($"tbl{nameof(DoctorSchedule)}");
                e.HasIndex(x => new { x.DoctorId, x.Day, x.Hour }).IsUnique();
                e.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<Appointment>(e =>
            {
                e.ToTable($"tbl{nameof(Appointment)}");
                e.HasIndex(x => x.Number).IsUnique();
                // A slot can be held by only one live appointment: the database is the last line of defence
                // against double booking (the booking service also checks overlaps in a serializable transaction).
                e.HasIndex(x => new { x.DoctorId, x.Start }).IsUnique()
                    .HasFilter("[Status] <> 'cancelled' AND [DeletedOn] IS NULL")
                    .HasDatabaseName("UX_tblAppointment_DoctorSlot");
                e.HasIndex(x => new { x.PatientId, x.Start });
                e.HasIndex(x => x.Start);
                e.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<AppointmentEvent>(e =>
            {
                e.ToTable($"tbl{nameof(AppointmentEvent)}");
                e.HasOne(x => x.Appointment).WithMany(a => a.Events).HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<VisitRecord>(e =>
            {
                e.ToTable($"tbl{nameof(VisitRecord)}");
                e.HasIndex(x => x.AppointmentId).IsUnique();
                e.HasOne(x => x.Appointment).WithOne().HasForeignKey<VisitRecord>(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<VisitMedicine>(e =>
            {
                e.ToTable($"tbl{nameof(VisitMedicine)}");
                e.HasOne(x => x.VisitRecord).WithMany(v => v.Medicines).HasForeignKey(x => x.VisitRecordId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<ServiceItem>().ToTable($"tbl{nameof(ServiceItem)}");
            builder.Entity<Invoice>(e =>
            {
                e.ToTable($"tbl{nameof(Invoice)}");
                e.HasIndex(x => x.Number).IsUnique();
                e.HasIndex(x => x.AppointmentId).IsUnique();
                e.HasIndex(x => new { x.Status, x.IssuedAt });
                e.HasOne(x => x.Appointment).WithOne().HasForeignKey<Invoice>(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<InvoiceItem>(e =>
            {
                e.ToTable($"tbl{nameof(InvoiceItem)}");
                e.HasOne(x => x.Invoice).WithMany(i => i.Items).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.ServiceItem).WithMany().HasForeignKey(x => x.ServiceItemId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<Payment>(e =>
            {
                e.ToTable($"tbl{nameof(Payment)}");
                e.HasOne(x => x.Invoice).WithMany(i => i.Payments).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<Notification>(e =>
            {
                e.ToTable($"tbl{nameof(Notification)}");
                e.HasIndex(x => x.At);
                e.HasIndex(x => new { x.DoctorId, x.At });
                e.HasIndex(x => new { x.PatientId, x.At });
                e.HasIndex(x => x.Key).IsUnique().HasFilter("[Key] IS NOT NULL");
                e.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<NotificationRead>(e =>
            {
                e.ToTable($"tbl{nameof(NotificationRead)}");
                e.HasIndex(x => new { x.NotificationId, x.UserId }).IsUnique();
                e.HasIndex(x => x.UserId);
                e.HasOne(x => x.Notification).WithMany(n => n.Reads).HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
            });
            // builder.Entity<{Entity}>().ToTable($"tbl{nameof({Entity})}");
        }
    }
}
