namespace MediSlot.Tests.Infrastructure
{
    /// <summary>
    /// Service-level helpers. Every call opens its own DI scope, because services keep one ResultModel per
    /// instance and a second call in the same scope would see the first call's result.
    /// </summary>
    public static class Clinic
    {
        public static T Get<T>(this AsyncServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

        // ------------------------------------------------------------------ Seeded people

        public static async Task<string> UserIdAsync(this MediSlotApp app, string userName)
        {
            await using var db = app.NewDbContext();
            return await db.User.Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync();
        }

        public static Task<string> AdminIdAsync(this MediSlotApp app) => app.UserIdAsync(DefaultString.AdminUserName);

        /// <summary>The doctor profile linked to a seeded doctor login, e.g. "ayesha.khan".</summary>
        public static async Task<int> DoctorIdAsync(this MediSlotApp app, string userName)
        {
            await using var db = app.NewDbContext();
            var userId = await db.User.Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync();
            return await db.Doctor.Where(d => d.UserId == userId).Select(d => d.Id).SingleAsync();
        }

        public static async Task<int> PatientIdByMrAsync(this MediSlotApp app, string mr)
        {
            await using var db = app.NewDbContext();
            return await db.Patient.Where(p => p.MrNumber == mr).Select(p => p.Id).SingleAsync();
        }

        // ------------------------------------------------------------------ Patients

        /// <summary>A unique, valid patient form (CNIC and mobile never clash with seeded or other test patients).</summary>
        public static PatientVM NewPatientForm(this MediSlotApp app, string sex = "M", int age = 35)
        {
            var n = app.NextSerial();
            return new PatientVM
            {
                FullName = $"Test Patient {Letters(n)}",
                FatherName = "Test Father",
                Cnic = $"42101{9000000 + n:0000000}{n % 9 + 1}",   // digits only: the service normalises it
                Phone = $"0300{7000000 + n:0000000}",
                Sex = sex,
                DateOfBirth = DateTime.Today.AddYears(-age),
                City = "Karachi",
                ReminderLanguage = "en",
                RemindBySms = true,
                RemindByApp = true
            };
        }

        public static async Task<PatientVM> CreatePatientAsync(this MediSlotApp app, string sex = "M", int age = 35)
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IPatientService>();
            svc.UserId = await app.AdminIdAsync();
            var result = await svc.CreateOrUpdate(app.NewPatientForm(sex, age));
            Assert.True(result.Success, result.Message);
            return Assert.IsType<PatientVM>(result.Data);
        }

        /// <summary>Names must be letters only (the form's rule), so serials are spelled with letters.</summary>
        public static string Letters(int n)
        {
            var s = "";
            do { s = (char)('a' + n % 26) + s; n /= 26; } while (n > 0);
            return char.ToUpperInvariant(s[0]) + s[1..];
        }

        // ------------------------------------------------------------------ Scheduling

        public static async Task<List<SlotVM>> SlotsAsync(this MediSlotApp app, int doctorId, DateTime day, DateTime? now = null)
        {
            await using var scope = app.Scope();
            return await scope.Get<IScheduleService>().Slots(doctorId, day, now ?? DateTime.Now);
        }

        /// <summary>A fresh test day on which the doctor works, and that day's free slots.</summary>
        public static async Task<(DateTime Day, List<SlotVM> Free)> WorkingDayAsync(this MediSlotApp app, int doctorId)
        {
            for (var i = 0; i < 14; i++)
            {
                var day = app.NextTestDay();
                var free = (await app.SlotsAsync(doctorId, day)).Where(s => s.State == "free").ToList();
                if (free.Count >= 4) return (day, free);
            }
            throw new InvalidOperationException($"Doctor {doctorId} has no working day in the next two weeks of test days.");
        }

        public static async Task<ResultModel> TryBookAsync(this MediSlotApp app, int patientId, int doctorId, DateTime start,
            string type = AppointmentType.Opd, string source = "desk", string? userId = null)
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IAppointmentService>();
            svc.UserId = userId ?? await app.AdminIdAsync();
            return await svc.Book(new BookingFormVM
            {
                PatientId = patientId,
                DoctorId = doctorId,
                Start = start,
                Type = type,
                Source = source,
                RemindHourBefore = true,
                RemindDayBefore = true,
                Note = "Booked by the test suite"
            }, DateTime.Now);
        }

        public static async Task<int> BookAsync(this MediSlotApp app, int patientId, int doctorId, DateTime start, string type = AppointmentType.Opd)
        {
            var result = await app.TryBookAsync(patientId, doctorId, start, type);
            Assert.True(result.Success, result.Message);
            return Assert.IsType<int>(result.Data);
        }

        /// <summary>
        /// A new doctor with every clinic hour open (OPD 2,000 · emergency 3,000 · follow-up 1,000, 20-minute slots).
        /// Lifecycle tests use their own doctor: seeding moves today's appointments along by the clock, so a seeded
        /// doctor may have someone "in consultation" right now, which blocks starting another visit.
        /// </summary>
        public static async Task<int> NewDoctorAsync(this MediSlotApp app)
        {
            await using var db = app.NewDbContext();
            var spec = await db.Specialization.Where(s => s.Name == "General Medicine").Select(s => s.Id).SingleAsync();
            int id;
            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IDoctorService>();
                svc.UserId = await app.AdminIdAsync();
                var r = await svc.Save(new DoctorVM
                {
                    FullName = $"Dr. Test {Letters(app.NextSerial())}", Room = "Room 9", PmdcNumber = "12345-P",
                    FeeOpd = 2000, FeeEmergency = 3000, FeeFollowUp = 1000, SlotMinutes = 20,
                    SpecializationIds = [spec], PrimarySpecializationId = spec
                });
                Assert.True(r.Success, r.Message);
                id = Assert.IsType<int>(r.Data);
            }
            await using (var scope = app.Scope())
            {
                var open = ClinicHours.Days.SelectMany(d => ClinicHours.Hours.Select(h => $"{d}-{h}")).ToList();
                var r = await scope.Get<IScheduleService>().SaveAvailability(new AvailabilityFormVM { DoctorId = id, Open = open, SlotMinutes = 20 }, DateTime.Now);
                Assert.True(r.Success, r.Message);
            }
            return id;
        }

        /// <summary>A new patient booked on a fresh day with a new doctor (or the given seeded doctor). Returns the appointment.</summary>
        public static async Task<Appointment> NewAppointmentAsync(this MediSlotApp app, string? doctor = null, int slotIndex = 0)
        {
            var doctorId = doctor == null ? await app.NewDoctorAsync() : await app.DoctorIdAsync(doctor);
            var patient = await app.CreatePatientAsync();
            var (_, free) = await app.WorkingDayAsync(doctorId);
            var id = await app.BookAsync(patient.Id, doctorId, free[slotIndex].Start);
            return await app.AppointmentAsync(id);
        }

        public static async Task<Appointment> AppointmentAsync(this MediSlotApp app, int id)
        {
            await using var db = app.NewDbContext();
            return await db.Appointment.AsNoTracking().Include(a => a.Events).SingleAsync(a => a.Id == id);
        }

        // ------------------------------------------------------------------ Lifecycle

        public static readonly ActorScope FrontDesk = new(true, null);

        public static async Task<ResultModel> MoveAsync(this MediSlotApp app, int id, string to, DateTime now,
            ActorScope? scope = null, string? seen = null, string? reason = null, string? userId = null)
        {
            if (seen == null) seen = (await app.AppointmentAsync(id)).Status;
            await using var s = app.Scope();
            var svc = s.Get<IAppointmentService>();
            svc.UserId = userId ?? await app.AdminIdAsync();
            return await svc.Transition(new TransitionFormVM { Id = id, To = to, Seen = seen, Reason = reason }, scope ?? FrontDesk, now);
        }

        /// <summary>Moves an appointment through the given statuses, each a few minutes apart on its own day.</summary>
        public static async Task WalkAsync(this MediSlotApp app, Appointment appt, params string[] statuses)
        {
            var now = appt.Start.AddMinutes(-30);
            foreach (var to in statuses)
            {
                var r = await app.MoveAsync(appt.Id, to, now, reason: to == AppointmentStatus.Cancelled ? "Patient request" : null);
                Assert.True(r.Success, $"{to}: {r.Message}");
                now = now.AddMinutes(10);
            }
        }

        // ------------------------------------------------------------------ Billing

        public static async Task<InvoiceVM?> InvoiceForAsync(this MediSlotApp app, int appointmentId)
        {
            await using var scope = app.Scope();
            return await scope.Get<IBillingService>().ForAppointment(appointmentId);
        }
    }
}
