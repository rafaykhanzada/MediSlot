using Core.Constants;
using Core.Data.DataContext;
using Core.Data.Entities;
using Core.Domain.Factories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Service.IServices;

namespace Service.Services
{
    /// <summary>
    /// Development-only sample data so every screen has realistic content.
    /// Each section only runs when its table is empty, so it is safe to run on every start.
    /// Seeded accounts use the DefaultPass setting (appsettings.json), like the admin account.
    /// </summary>
    public partial class DemoDataSeeder(ApplicationDbContext db, UserManager<User> userManager, ILogger<DemoDataSeeder> logger) : IDemoDataSeeder
    {
        private readonly ApplicationDbContext _db = db;
        private readonly UserManager<User> _userManager = userManager;
        private readonly ILogger<DemoDataSeeder> _logger = logger;

        // Fixed seed so every fresh database gets the same data.
        private readonly Random _rng = new(20261207);

        public async Task SeedAsync()
        {
            try
            {
                await SeedPatientsAsync();
                await SeedDoctorsAsync();
                await SeedStaffAsync();
                await SeedSchedulingAsync();
                await SeedBillingAsync();
                await SeedNotificationsAsync();
                await SeedPortalAccountsAsync();
                await SyncDemoPasswordsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Demo data seeding failed");
            }
        }

        // ------------------------------------------------------------------ Patients
        private static readonly (string Name, string Urdu, string Father, string Mr, string Cnic, string Phone, int Age, string Sex, string? Blood, string Area, string? Allergy, string? Condition)[] DesignPatients =
        [
            ("Ahmed Raza", "احمد رضا", "Ghulam Raza", "MR-2026-00412", "35202-1234567-1", "+92 300 1234567", 42, "M", "B+", "Gulshan-e-Iqbal", "Penicillin", "Hypertension"),
            ("Zainab Bibi", "زینب بی بی", "Muhammad Akram", "MR-2025-01877", "35201-7654321-2", "+92 333 7788990", 29, "F", "O+", "Gulistan-e-Johar", null, null),
            ("Muhammad Asif", "محمد آصف", "Asif Iqbal", "MR-2024-00931", "35202-5566778-3", "+92 300 4433221", 7, "M", "A+", "Clifton Block 5", null, "Asthma"),
            ("Hira Nawaz", "حرا نواز", "Nawaz Ahmed", "MR-2026-00208", "35401-2233445-4", "+92 302 9988776", 34, "F", "B-", "Township", null, null),
            ("Imran Siddiqui", "عمران صدیقی", "Rafiq Siddiqui", "MR-2023-02219", "35202-8899001-5", "+92 322 1188776", 56, "M", "AB+", "DHA Phase 5", "Sulfa", "Type 2 diabetes"),
            ("Saima Yousaf", "صائمہ یوسف", "Muhammad Yousaf", "MR-2025-00655", "35202-3344556-6", "+92 334 2211009", 31, "F", "O-", "Faisal Town", null, null),
            ("Faisal Mehmood", "فیصل محمود", "Mehmood Akhtar", "MR-2022-01402", "35201-6677889-7", "+92 321 4455667", 47, "M", "A-", "Iqbal Town", null, "Hypertension"),
            ("Usama Farooq", "اسامہ فاروق", "Farooq Ahmad", "MR-2026-00398", "35202-9900112-8", "+92 345 1122334", 23, "M", "B+", "Wapda Town", null, null),
            ("Nadia Hussain", "نادیہ حسین", "Hussain Shah", "MR-2024-01120", "35202-1122334-0", "+92 300 8877665", 38, "F", "A+", "PECHS", "Aspirin", null),
            ("Kamran Ali", "کامران علی", "Ali Raza", "MR-2021-00777", "35201-4455667-9", "+92 311 5566778", 61, "M", "O+", "North Nazimabad", null, "Coronary artery disease")
        ];

        private static readonly string[] MaleFirst = ["Ali", "Bilal", "Hamza", "Usman", "Hassan", "Zeeshan", "Adnan", "Waqas", "Naveed", "Tariq", "Saad", "Junaid", "Shahid", "Rizwan", "Arslan"];
        private static readonly string[] FemaleFirst = ["Ayesha", "Fatima", "Maryam", "Sana", "Rabia", "Amna", "Mehwish", "Iqra", "Sadia", "Nimra", "Kiran", "Shazia", "Bushra", "Hina", "Asma"];
        private static readonly string[] Last = ["Khan", "Malik", "Butt", "Chaudhry", "Sheikh", "Qureshi", "Javed", "Aslam", "Bashir", "Rehman", "Anwar", "Iqbal", "Mirza", "Abbasi", "Hashmi"];
        private static readonly string[] Areas = ["Gulshan-e-Iqbal", "Clifton", "DHA Phase 6", "North Nazimabad", "PECHS", "Gulistan-e-Johar", "Bahadurabad", "Federal B Area", "Nazimabad", "Malir Cantt"];
        private static readonly string[] Cities = ["Karachi", "Karachi", "Karachi", "Karachi", "Hyderabad", "Thatta", "Jamshoro"];
        private static readonly string[] Bloods = ["A+", "B+", "O+", "AB+", "A-", "B-", "O-", "AB-"];

        private async Task SeedPatientsAsync()
        {
            if (await _db.Patient.AnyAsync()) return;

            var today = DateTime.Today;
            var list = new List<Patient>();
            foreach (var d in DesignPatients)
            {
                list.Add(new Patient
                {
                    MrNumber = d.Mr,
                    FullName = d.Name,
                    UrduName = d.Urdu,
                    FatherName = d.Father,
                    Cnic = d.Cnic,
                    Phone = d.Phone,
                    DateOfBirth = today.AddYears(-d.Age).AddDays(-_rng.Next(20, 300)),
                    Sex = d.Sex,
                    BloodGroup = d.Blood,
                    City = "Karachi",
                    Address = $"House {_rng.Next(1, 200)}, Street {_rng.Next(1, 30)}, {d.Area}",
                    EmergencyContactName = d.Sex == "M" ? $"{FemaleFirst[_rng.Next(FemaleFirst.Length)]} {d.Name.Split(' ')[^1]}" : d.Father,
                    EmergencyContactPhone = $"+92 30{_rng.Next(0, 10)} {_rng.Next(1000000, 9999999)}",
                    ReminderLanguage = _rng.Next(2) == 0 ? "ur" : "en",
                    RemindBySms = true,
                    RemindByApp = _rng.Next(3) > 0,
                    RemindByWhatsApp = _rng.Next(3) == 0,
                    Allergies = d.Allergy,
                    Conditions = d.Condition,
                    CreatedOn = new DateTime(int.Parse(d.Mr[3..7]), _rng.Next(1, 12), _rng.Next(1, 28), 10, 0, 0),
                    IsActive = true
                });
            }

            var seq = 500;
            for (var i = 0; i < 38; i++)
            {
                var female = i % 2 == 0;
                var first = female ? FemaleFirst[i % FemaleFirst.Length] : MaleFirst[i % MaleFirst.Length];
                var last = Last[(i * 7) % Last.Length];
                var year = today.Year - (i % 4);
                var created = i < 6
                    ? today.AddDays(-(i * 3) - 1)                       // a few this month
                    : new DateTime(year, 1 + (i % 12), 1 + (i % 27), 11, 0, 0);
                if (created > today) created = today.AddDays(-1);
                list.Add(new Patient
                {
                    MrNumber = $"MR-{created.Year}-{seq++:00000}",
                    FullName = $"{first} {last}",
                    FatherName = $"{MaleFirst[(i + 3) % MaleFirst.Length]} {last}",
                    Cnic = $"3{(i % 3) + 5}20{(i % 2) + 1}-{(4000000 + i * 104729) % 9000000 + 1000000}-{(i % 9) + 1}",
                    Phone = $"+92 3{(i % 5) * 10 + 1:00} {(2000000 + i * 389113) % 8000000 + 1000000}",
                    DateOfBirth = today.AddYears(-(5 + (i * 13) % 70)).AddDays(-(i * 11 % 365)),
                    Sex = female ? "F" : "M",
                    BloodGroup = i % 5 == 0 ? null : Bloods[i % Bloods.Length],
                    City = Cities[i % Cities.Length],
                    Address = $"House {10 + i}, Street {1 + i % 20}, {Areas[i % Areas.Length]}",
                    ReminderLanguage = i % 3 == 0 ? "ur" : "en",
                    RemindBySms = true,
                    RemindByApp = i % 4 != 0,
                    RemindByWhatsApp = i % 5 == 0,
                    Allergies = i % 9 == 0 ? "Penicillin" : null,
                    Conditions = i % 7 == 0 ? "Hypertension" : i % 11 == 0 ? "Type 2 diabetes" : null,
                    CreatedOn = created,
                    IsActive = true
                });
            }

            _db.Patient.AddRange(list);
            await _db.SaveChangesAsync();
            _logger.LogInformation("Seeded {Count} demo patients.", list.Count);
        }

        // ------------------------------------------------------------------ Doctors & specializations
        private static readonly string[] SpecNames = ["Cardiology", "Gynecology", "Pediatrics", "General Medicine", "Orthopedics", "Dermatology", "ENT", "Echocardiography", "Obstetrics", "Emergency", "Cosmetology"];

        private static readonly (string User, string Name, string[] Specs, string Quals, string Room, int Years, string? Langs, decimal Opd, decimal? Emg, decimal Fu, int Slot, bool Leave, bool Call)[] SeedDoctors =
        [
            ("ayesha.khan", "Dr. Ayesha Khan", ["Cardiology", "Echocardiography"], "MBBS, FCPS", "Room 4", 12, "Urdu, English, Punjabi", 3000, 5000, 1500, 30, false, false),
            ("fatima.malik", "Dr. Fatima Malik", ["Gynecology", "Obstetrics"], "MBBS, FCPS", "Room 2", 9, null, 2500, 4500, 1200, 30, false, false),
            ("usman.tariq", "Dr. Usman Tariq", ["Pediatrics"], "MBBS, DCH", "Room 1", 7, null, 2000, 4000, 1000, 20, false, false),
            ("bilal.hussain", "Dr. Bilal Hussain", ["General Medicine", "Emergency"], "MBBS", "ER", 5, null, 1500, 3500, 800, 15, false, true),
            ("hamza.sheikh", "Dr. Hamza Sheikh", ["Orthopedics"], "MBBS, MS Ortho", "Room 3", 11, null, 2500, 4500, 1200, 30, false, false),
            ("sana.iqbal", "Dr. Sana Iqbal", ["Dermatology", "Cosmetology"], "MBBS, FCPS", "Room 5", 6, null, 2000, null, 1000, 20, true, false)
        ];

        private async Task SeedDoctorsAsync()
        {
            if (!await _db.Specialization.AnyAsync())
            {
                // The admin's Specializations card lists these; ENT starts with no doctors, as in the design.
                foreach (var name in SpecNames)
                    _db.Specialization.Add(new Specialization { Name = name, CreatedOn = DateTime.Now, IsActive = true });
                await _db.SaveChangesAsync();
            }
            if (await _db.Doctor.AnyAsync()) return;

            var specs = await _db.Specialization.ToDictionaryAsync(s => s.Name, s => s.Id);
            foreach (var d in SeedDoctors)
            {
                var email = $"{d.User}@aims.edu.pk";
                var user = await EnsureUserAsync(d.User, email, d.Name, ApplicationRole.Doctor);
                var doctor = new Doctor
                {
                    FullName = d.Name,
                    Email = email,
                    Phone = $"+92 300 {_rng.Next(1000000, 9999999)}",
                    PmdcNumber = $"{_rng.Next(10000, 99999)}-P",
                    Qualifications = d.Quals,
                    Room = d.Room,
                    ExperienceYears = d.Years,
                    Languages = d.Langs,
                    FeeOpd = d.Opd,
                    FeeEmergency = d.Emg,
                    FeeFollowUp = d.Fu,
                    SlotMinutes = d.Slot,
                    IsOnLeave = d.Leave,
                    IsOnCall = d.Call,
                    UserId = user?.Id,
                    CreatedOn = DateTime.Now.AddYears(-1),
                    IsActive = true
                };
                for (var i = 0; i < d.Specs.Length; i++)
                    doctor.Specializations.Add(new DoctorSpecialization { SpecializationId = specs[d.Specs[i]], IsPrimary = i == 0 });
                _db.Doctor.Add(doctor);
            }
            await _db.SaveChangesAsync();
            _logger.LogInformation("Seeded {Count} demo doctors.", SeedDoctors.Length);
        }

        // ------------------------------------------------------------------ Front desk + admin (Admin artboard)
        private static readonly (string User, string Name, string Role, string? Desk, string Phone)[] SeedStaff =
        [
            ("rabia.saleem", "Rabia Saleem", ApplicationRole.Receptionist, "Counter 1 · Main reception", "+92 321 4567812"),
            ("asma.javed", "Asma Javed", ApplicationRole.Receptionist, "Counter 2 · OPD", "+92 333 9081726"),
            ("kashif.mahmood", "Kashif Mahmood", ApplicationRole.Admin, null, "+92 300 8456123")
        ];

        private async Task SeedStaffAsync()
        {
            foreach (var s in SeedStaff)
            {
                if (await _userManager.FindByNameAsync(s.User) != null) continue;
                var user = await EnsureUserAsync(s.User, $"{s.User}@aims.edu.pk", s.Name, s.Role);
                if (user == null) continue;
                user.Desk = s.Desk;
                user.PhoneNumber = s.Phone;
                await _userManager.UpdateAsync(user);
                _logger.LogInformation("Seeded staff account {User}.", s.User);
            }

            // A doctor who was invited but hasn't set a password yet ("Invited" in the staff list).
            if (await _userManager.FindByNameAsync("owais.qureshi") == null)
            {
                var ent = await _db.Specialization.Where(x => x.Name == "ENT" && x.DeletedOn == null).Select(x => (int?)x.Id).FirstOrDefaultAsync();
                if (ent == null) return;
                var owais = UserFactory.CreateAccount(AccountKind.Doctor, "owais.qureshi", "Dr. Owais Qureshi",
                    email: "owais.qureshi@aims.edu.pk", phone: "+92 333 4567890");
                if (!(await _userManager.CreateAsync(owais)).Succeeded) return;
                await _userManager.AddToRoleAsync(owais, ApplicationRole.Doctor);
                var doctor = new Doctor
                {
                    FullName = owais.Name,
                    Email = owais.Email,
                    Phone = owais.PhoneNumber,
                    PmdcNumber = "55821-P",
                    FeeOpd = 2000,
                    FeeEmergency = 4000,
                    FeeFollowUp = 1000,
                    SlotMinutes = 30,
                    UserId = owais.Id,
                    CreatedOn = DateTime.Now,
                    IsActive = true
                };
                doctor.Specializations.Add(new DoctorSpecialization { SpecializationId = ent.Value, IsPrimary = true });
                _db.Doctor.Add(doctor);
                await _db.SaveChangesAsync();
            }
        }

        private static AccountKind KindFor(string role) => role switch
        {
            ApplicationRole.Admin => AccountKind.Admin,
            ApplicationRole.Doctor => AccountKind.Doctor,
            ApplicationRole.Patient => AccountKind.Patient,
            _ => AccountKind.Receptionist
        };

        /// <summary>
        /// Keeps every seeded demo login (doctors, front desk, portal patients) on the current DefaultPass, the
        /// way SeedService does for admin: accounts seeded under an older value would otherwise fail to sign in.
        /// Also clears failed attempts and lockouts. This seeder only runs in Development (Program.cs);
        /// accounts created through the app are never touched.
        /// </summary>
        private async Task SyncDemoPasswordsAsync()
        {
            var password = DefaultString.Password;
            if (string.IsNullOrWhiteSpace(password)) return;

            var userNames = SeedDoctors.Select(d => d.User).Concat(SeedStaff.Select(s => s.User)).Concat(PortalPatients);
            var reset = 0;
            foreach (var userName in userNames)
            {
                var user = await _userManager.FindByNameAsync(userName);
                if (user == null || user.PasswordHash == null) continue;   // not seeded yet, or an open invite
                if (!await _userManager.CheckPasswordAsync(user, password))
                {
                    var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                    var r = await _userManager.ResetPasswordAsync(user, token, password);
                    if (!r.Succeeded)
                    {
                        _logger.LogWarning("Development: could not reset {User}: {Errors}", userName, string.Join("; ", r.Errors.Select(e => e.Description)));
                        continue;
                    }
                    reset++;
                }
                if (user.AccessFailedCount > 0 || user.LockoutEnd != null)
                {
                    await _userManager.ResetAccessFailedCountAsync(user);
                    await _userManager.SetLockoutEndDateAsync(user, null);
                }
            }
            if (reset > 0) _logger.LogInformation("Development: {Count} demo account password(s) reset to DefaultPass.", reset);
        }

        /// <summary>Creates (or finds) a login for seeded staff / patients, using the DefaultPass setting.</summary>
        private async Task<User?> EnsureUserAsync(string userName, string email, string name, string role)
        {
            var user = await _userManager.FindByNameAsync(userName);
            if (user != null) return user;

            var password = DefaultString.Password;
            if (string.IsNullOrWhiteSpace(password)) return null;

            user = UserFactory.CreateAccount(KindFor(role), userName, name, email, emailConfirmed: true);
            var created = await _userManager.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                _logger.LogWarning("Could not seed user {User}: {Errors}", userName, string.Join("; ", created.Errors.Select(e => e.Description)));
                return null;
            }
            await _userManager.AddToRoleAsync(user, role);
            return user;
        }
    }
}
