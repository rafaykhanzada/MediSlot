namespace MediSlot.Tests.Modules
{
    /// <summary>Module 4 — slots and the booking wizard, with the server-side clash check.</summary>
    [Collection(AppCollection.Name)]
    public class M05_BookingTests(MediSlotApp app)
    {
        [Fact]
        public async Task Slots_follow_clinic_hours_and_skip_the_break()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var (day, _) = await app.WorkingDayAsync(doctor);
            var slots = await app.SlotsAsync(doctor, day);
            Assert.NotEmpty(slots);
            Assert.All(slots, s =>
            {
                Assert.Contains(s.Start.Hour, ClinicHours.Hours);
                Assert.True(s.End <= day.AddHours(ClinicHours.Close));
                Assert.Equal(30, (s.End - s.Start).TotalMinutes);   // Dr. Ayesha's slot length
            });
        }

        [Fact]
        public async Task No_slots_on_Sunday()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var sunday = DateTime.Today.AddDays(30);
            while (sunday.DayOfWeek != DayOfWeek.Sunday) sunday = sunday.AddDays(1);
            Assert.Empty(await app.SlotsAsync(doctor, sunday));
        }

        [Fact]
        public async Task Past_slots_are_marked_past()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var (day, _) = await app.WorkingDayAsync(doctor);
            var slots = await app.SlotsAsync(doctor, day, now: day.AddHours(23));
            Assert.All(slots, s => Assert.Equal("past", s.State));
        }

        [Fact]
        public async Task Booking_creates_a_requested_appointment_with_fee_number_and_log()
        {
            var appt = await app.NewAppointmentAsync("ayesha.khan");
            Assert.Equal(AppointmentStatus.Requested, appt.Status);
            Assert.Equal(3000, appt.Fee);   // Dr. Ayesha Khan's OPD fee
            Assert.True(appt.Number > 2000);
            Assert.Equal("desk", appt.Source);
            Assert.Single(appt.Events);
            Assert.Equal(AppointmentStatus.Requested, appt.Events.Single().ToStatus);
        }

        [Fact]
        public async Task Fee_follows_the_appointment_type()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var (_, free) = await app.WorkingDayAsync(doctor);
            var fu = await app.BookAsync((await app.CreatePatientAsync()).Id, doctor, free[0].Start, AppointmentType.FollowUp);
            var emg = await app.BookAsync((await app.CreatePatientAsync()).Id, doctor, free[1].Start, AppointmentType.Emergency);
            Assert.Equal(1500, (await app.AppointmentAsync(fu)).Fee);
            Assert.Equal(5000, (await app.AppointmentAsync(emg)).Fee);
        }

        [Fact]
        public async Task A_taken_slot_is_refused_with_nearby_alternatives()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var (_, free) = await app.WorkingDayAsync(doctor);
            await app.BookAsync((await app.CreatePatientAsync()).Id, doctor, free[1].Start);

            var r = await app.TryBookAsync((await app.CreatePatientAsync()).Id, doctor, free[1].Start);
            Assert.False(r.Success);
            Assert.Equal(AppointmentService.SlotTaken, r.Message);
            var alternatives = Assert.IsType<List<DateTime>>(r.Data);
            Assert.NotEmpty(alternatives);
            Assert.DoesNotContain(free[1].Start, alternatives);
        }

        [Fact]
        public async Task Two_simultaneous_bookings_for_one_slot_give_exactly_one_appointment()
        {
            var doctor = await app.DoctorIdAsync("fatima.malik");
            var (_, free) = await app.WorkingDayAsync(doctor);
            var a = await app.CreatePatientAsync("F");
            var b = await app.CreatePatientAsync("F");
            var start = free[2].Start;

            var results = await Task.WhenAll(app.TryBookAsync(a.Id, doctor, start), app.TryBookAsync(b.Id, doctor, start));

            Assert.Equal(1, results.Count(r => r.Success));
            Assert.Equal(AppointmentService.SlotTaken, results.Single(r => !r.Success).Message);
            await using var db = app.NewDbContext();
            Assert.Equal(1, await db.Appointment.CountAsync(x => x.DoctorId == doctor && x.Start == start && x.Status != AppointmentStatus.Cancelled));
        }

        [Fact]
        public async Task A_patient_cannot_be_in_two_places_at_once()
        {
            var ayesha = await app.DoctorIdAsync("ayesha.khan");
            var hamza = await app.DoctorIdAsync("hamza.sheikh");
            var patient = await app.CreatePatientAsync();
            DateTime? shared = null;
            for (var i = 0; i < 14 && shared == null; i++)
            {
                var day = app.NextTestDay();
                var a = (await app.SlotsAsync(ayesha, day)).Where(s => s.State == "free").Select(s => s.Start).ToHashSet();
                shared = (await app.SlotsAsync(hamza, day)).FirstOrDefault(s => s.State == "free" && a.Contains(s.Start))?.Start;
            }
            Assert.NotNull(shared);

            await app.BookAsync(patient.Id, ayesha, shared!.Value);
            var r = await app.TryBookAsync(patient.Id, hamza, shared.Value);
            Assert.False(r.Success);
            Assert.Contains("already has an appointment", r.Message);
        }

        [Fact]
        public async Task Times_outside_the_doctors_hours_are_refused()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var (day, _) = await app.WorkingDayAsync(doctor);
            var r = await app.TryBookAsync((await app.CreatePatientAsync()).Id, doctor, day.AddHours(13).AddMinutes(30));   // lunch break
            Assert.False(r.Success);
            Assert.Contains("isn't in", r.Message);
        }

        [Fact]
        public async Task Doctors_on_leave_cannot_be_booked()
        {
            var sana = await app.DoctorIdAsync("sana.iqbal");   // seeded on leave
            var r = await app.TryBookAsync((await app.CreatePatientAsync("F")).Id, sana, app.NextTestDay().AddHours(10));
            Assert.False(r.Success);
            Assert.Contains("on leave", r.Message);
        }

        [Fact]
        public async Task Unknown_patient_doctor_or_type_is_refused()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var patient = await app.CreatePatientAsync();
            var start = app.NextTestDay().AddHours(10);
            Assert.False((await app.TryBookAsync(int.MaxValue, doctor, start)).Success);
            Assert.False((await app.TryBookAsync(patient.Id, int.MaxValue, start)).Success);
            Assert.False((await app.TryBookAsync(patient.Id, doctor, start, type: "spa")).Success);
        }

        [Fact]
        public async Task A_cancelled_slot_can_be_booked_again()
        {
            var appt = await app.NewAppointmentAsync(slotIndex: 3);
            var r = await app.MoveAsync(appt.Id, AppointmentStatus.Cancelled, DateTime.Now, reason: "Patient request");
            Assert.True(r.Success, r.Message);
            await app.BookAsync((await app.CreatePatientAsync()).Id, appt.DoctorId, appt.Start);
        }

        [Fact]
        public async Task Wizard_walks_patient_type_doctor_slot_review()
        {
            var doctor = await app.DoctorIdAsync("ayesha.khan");
            var patient = await app.CreatePatientAsync();
            var (day, free) = await app.WorkingDayAsync(doctor);
            var q = new BookingQueryVM { PatientId = patient.Id, Type = AppointmentType.Opd, DoctorId = doctor, Date = day, Time = free[0].Start.ToString("HH:mm"), Step = 5 };

            await using (var scope = app.Scope())
            {
                var vm = await scope.Get<IAppointmentService>().Booking(q, DateTime.Now);
                Assert.Equal(5, vm.Step);
                Assert.Equal(free[0].Start, vm.Start);
                Assert.Equal(3000, vm.Fee);
                Assert.False(vm.Conflict);
            }

            await app.BookAsync((await app.CreatePatientAsync()).Id, doctor, free[0].Start);

            await using (var scope = app.Scope())
            {
                var vm = await scope.Get<IAppointmentService>().Booking(q, DateTime.Now);
                Assert.True(vm.Conflict, "review step should show the conflict variant once the slot is taken");
                Assert.NotEmpty(vm.Alternatives);
            }
        }

        [Fact]
        public async Task Wizard_step_one_searches_patients()
        {
            await using var scope = app.Scope();
            var vm = await scope.Get<IAppointmentService>().Booking(new BookingQueryVM { Q = "Zainab" }, DateTime.Now);
            Assert.Equal(1, vm.Step);
            Assert.Contains(vm.Patients, p => p.Name == "Zainab Bibi");
        }

        // ------------------------------------------------------------------ Screens

        [Fact]
        public async Task Reception_books_through_the_wizard_and_a_second_desk_gets_409()
        {
            var doctor = await app.DoctorIdAsync("usman.tariq");
            var (day, free) = await app.WorkingDayAsync(doctor);
            var child1 = await app.CreatePatientAsync(age: 6);
            var child2 = await app.CreatePatientAsync(age: 8);
            var time = free[0].Start.ToString("HH:mm");
            string Review(int pid) => $"/appointment/book?patientId={pid}&type=opd&doctorId={doctor}&date={day:yyyy-MM-dd}&time={time}&step=5";

            using var rabia = await WebSession.StaffAsync(app, "rabia.saleem");
            using var asma = await WebSession.StaffAsync(app, "asma.javed");
            var token2 = await asma.TokenAsync(Review(child2.Id));   // Asma opened her review page first

            var res = await rabia.PostAsync("/appointment/book", Review(child1.Id),
                ("PatientId", child1.Id.ToString()), ("DoctorId", doctor.ToString()), ("Type", "opd"),
                ("Start", free[0].Start.ToString("yyyy-MM-ddTHH:mm:ss")), ("RemindDayBefore", "true"));
            var booked = ResponseAssert.Redirects(res, "/appointment/booked");
            await rabia.HtmlAsync(booked);

            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["PatientId"] = child2.Id.ToString(), ["DoctorId"] = doctor.ToString(), ["Type"] = "opd",
                ["Start"] = free[0].Start.ToString("yyyy-MM-ddTHH:mm:ss"), ["__RequestVerificationToken"] = token2
            });
            var lost = await asma.Client.PostAsync("/appointment/book", form);
            Assert.Equal(HttpStatusCode.Conflict, lost.StatusCode);
        }

        [Fact]
        public async Task Doctors_cannot_open_the_booking_wizard()
        {
            using var s = await WebSession.StaffAsync(app, "ayesha.khan");
            ResponseAssert.AccessDenied(await s.GetAsync("/appointment/book"));
        }
    }
}
