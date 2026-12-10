using Microsoft.AspNetCore.Identity;

namespace MediSlot.Tests.Modules
{
    /// <summary>Module 0 — groundwork: migrations, roles, admin and demo data from a fresh database.</summary>
    [Collection(AppCollection.Name)]
    public class M00_StartupTests(MediSlotApp app)
    {
        [Fact]
        public async Task All_migrations_are_applied()
        {
            await using var db = app.NewDbContext();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.True((await db.Database.GetAppliedMigrationsAsync()).Count() >= 7);
        }

        [Fact]
        public async Task Every_role_is_seeded()
        {
            await using var db = app.NewDbContext();
            var roles = await db.Role.Select(r => r.Name).ToListAsync();
            foreach (var role in ApplicationRole.All) Assert.Contains(role, roles);
        }

        [Fact]
        public async Task Admin_account_is_seeded_in_the_admin_role()
        {
            await using var db = app.NewDbContext();
            var admin = await db.User.SingleAsync(u => u.UserName == DefaultString.AdminUserName);
            Assert.True(admin.IsActive);
            var adminRole = await db.Role.SingleAsync(r => r.Name == ApplicationRole.Admin);
            Assert.True(await db.UserRoles.AnyAsync(ur => ur.UserId == admin.Id && ur.RoleId == adminRole.Id));
        }

        [Fact]
        public async Task Development_start_brings_the_admin_back_in_line_with_config()
        {
            // An admin created by an older run: different email and password from today's config.
            using (var scope = app.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                var admin = (await users.FindByNameAsync(DefaultString.AdminUserName))!;
                await users.SetEmailAsync(admin, "admin@old-name.local");
                await users.ResetPasswordAsync(admin, await users.GeneratePasswordResetTokenAsync(admin), "OldPass1");
            }

            using (var scope = app.Services.CreateScope())
                Assert.True((await scope.ServiceProvider.GetRequiredService<ISeedService>().SeedAsync()).Success);

            using var s = new WebSession(app);
            ResponseAssert.Redirects(await s.LoginAsync(DefaultString.AdminEmail, MediSlotApp.Password), "/Dashboard/Index");
        }

        [Fact]
        public async Task Demo_data_covers_every_module()
        {
            await using var db = app.NewDbContext();
            Assert.True(await db.Patient.CountAsync() >= 48, "patients");
            Assert.True(await db.Specialization.CountAsync() >= 11, "specializations");
            Assert.True(await db.Doctor.CountAsync() >= 6, "doctors");
            Assert.True(await db.DoctorSchedule.AnyAsync(), "doctor schedules");
            Assert.True(await db.Appointment.CountAsync() > 500, "appointments");
            Assert.True(await db.AppointmentEvent.AnyAsync(), "appointment activity log");
            Assert.True(await db.ServiceItem.AnyAsync(), "service catalogue");
            Assert.True(await db.Invoice.AnyAsync(), "invoices");
            Assert.True(await db.Payment.AnyAsync(), "payments");
            Assert.True(await db.VisitRecord.AnyAsync(), "visit records");
            Assert.True(await db.Notification.AnyAsync(), "notifications");
            Assert.Equal(3, await db.Patient.CountAsync(p => p.UserId != null && p.MrNumber.StartsWith("MR-") &&
                                                         (p.MrNumber == "MR-2026-00412" || p.MrNumber == "MR-2025-01877" || p.MrNumber == "MR-2026-00208")));
        }

        [Fact]
        public async Task Seeded_appointments_never_double_book_a_doctor()
        {
            await using var db = app.NewDbContext();
            var clashes = await db.Appointment
                .Where(a => a.Status != AppointmentStatus.Cancelled && a.DeletedOn == null)
                .GroupBy(a => new { a.DoctorId, a.Start })
                .CountAsync(g => g.Count() > 1);
            Assert.Equal(0, clashes);
        }
    }
}
