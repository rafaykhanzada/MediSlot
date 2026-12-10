namespace MediSlot.Tests.Modules
{
    /// <summary>Module 2 — doctors & specializations; module 4's weekly availability grid.</summary>
    [Collection(AppCollection.Name)]
    public class M03_DoctorTests(MediSlotApp app)
    {
        private async Task<int> SpecIdAsync(string name)
        {
            await using var db = app.NewDbContext();
            return await db.Specialization.Where(s => s.Name == name).Select(s => s.Id).SingleAsync();
        }

        private async Task<int> NewDoctorAsync(decimal? emergencyFee = 2500, bool onLeave = false)
        {
            var spec = await SpecIdAsync("General Medicine");
            await using var scope = app.Scope();
            var svc = scope.Get<IDoctorService>();
            svc.UserId = await app.AdminIdAsync();
            var r = await svc.Save(new DoctorVM
            {
                FullName = $"Dr. Test {Clinic.Letters(app.NextSerial())}",
                Room = "Room 9",
                FeeOpd = 1800,
                FeeFollowUp = 900,
                FeeEmergency = emergencyFee,
                SlotMinutes = 20,
                IsOnLeave = onLeave,
                SpecializationIds = [spec],
                PrimarySpecializationId = spec
            });
            Assert.True(r.Success, r.Message);
            return Assert.IsType<int>(r.Data);
        }

        // ------------------------------------------------------------------ Doctors

        [Fact]
        public async Task Directory_lists_the_seeded_doctors_with_specializations()
        {
            await using var scope = app.Scope();
            var r = await scope.Get<IDoctorService>().GetDirectory(null, null);
            var dir = Assert.IsType<DoctorDirectoryVM>(r.Data);
            Assert.True(dir.TotalDoctors >= 6);
            Assert.Contains(dir.Doctors, d => d.FullName == "Dr. Ayesha Khan");
            Assert.Contains("Cardiology", dir.Specs);
        }

        [Fact]
        public async Task Directory_filters_by_specialization()
        {
            await using var scope = app.Scope();
            var dir = Assert.IsType<DoctorDirectoryVM>((await scope.Get<IDoctorService>().GetDirectory("Pediatrics", null)).Data);
            Assert.Contains(dir.Doctors, d => d.FullName == "Dr. Usman Tariq");
            Assert.DoesNotContain(dir.Doctors, d => d.FullName == "Dr. Ayesha Khan");
        }

        [Fact]
        public async Task Create_and_edit_a_doctor()
        {
            var id = await NewDoctorAsync();
            DoctorVM vm;
            await using (var scope = app.Scope())
                vm = Assert.IsType<DoctorVM>((await scope.Get<IDoctorService>().Get(id)).Data);
            Assert.Equal(1800, vm.FeeOpd);
            Assert.Equal(20, vm.SlotMinutes);

            vm.FeeOpd = 2200;
            vm.IsOnCall = true;
            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IDoctorService>();
                svc.UserId = await app.AdminIdAsync();
                var r = await svc.Save(vm);
                Assert.True(r.Success, r.Message);
            }
            await using (var scope = app.Scope())
            {
                var card = await scope.Get<IDoctorService>().GetCard(id);
                Assert.NotNull(card);
                Assert.True(card!.IsOnCall);
            }
        }

        [Fact]
        public async Task A_doctor_needs_a_specialization()
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IDoctorService>();
            svc.UserId = await app.AdminIdAsync();
            var r = await svc.Save(new DoctorVM { FullName = "Dr. No Spec", FeeOpd = 1000, FeeFollowUp = 500, SpecializationIds = [] });
            Assert.False(r.Success);
        }

        [Fact]
        public async Task Doctor_login_finds_its_own_profile()
        {
            var userId = await app.UserIdAsync("ayesha.khan");
            await using var scope = app.Scope();
            var card = await scope.Get<IDoctorService>().GetByUser(userId);
            Assert.Equal("Dr. Ayesha Khan", card?.FullName);
        }

        // ------------------------------------------------------------------ Specializations

        [Fact]
        public async Task Add_and_remove_a_specialization()
        {
            var name = "Test Spec " + Clinic.Letters(app.NextSerial());
            await using (var scope = app.Scope())
                Assert.True((await scope.Get<ISpecializationService>().Add(name)).Success);
            await using (var scope = app.Scope())
                Assert.False((await scope.Get<ISpecializationService>().Add(name)).Success);   // duplicate

            int id;
            await using (var scope = app.Scope())
                id = (await scope.Get<ISpecializationService>().List()).Single(s => s.Name == name).Id;
            await using (var scope = app.Scope())
                Assert.True((await scope.Get<ISpecializationService>().Remove(id)).Success);
            await using (var scope = app.Scope())
                Assert.DoesNotContain(await scope.Get<ISpecializationService>().List(), s => s.Id == id);
        }

        [Fact]
        public async Task A_specialization_with_doctors_cannot_be_removed()
        {
            var id = await SpecIdAsync("Cardiology");
            await using var scope = app.Scope();
            var r = await scope.Get<ISpecializationService>().Remove(id);
            Assert.False(r.Success);
            Assert.Contains("Reassign doctors", r.Message);
        }

        [Fact]
        public async Task Blank_specialization_name_is_refused()
        {
            await using var scope = app.Scope();
            Assert.False((await scope.Get<ISpecializationService>().Add("  ")).Success);
        }

        // ------------------------------------------------------------------ Weekly availability

        [Fact]
        public async Task Opening_hours_creates_bookable_slots()
        {
            var id = await NewDoctorAsync();
            var day = app.NextTestDay();
            var weekday = ClinicHours.DayOf(day);
            Assert.Empty(await app.SlotsAsync(id, day));

            await using (var scope = app.Scope())
            {
                var r = await scope.Get<IScheduleService>().SaveAvailability(
                    new AvailabilityFormVM { DoctorId = id, Open = [$"{weekday}-10", $"{weekday}-16"], SlotMinutes = 20 }, DateTime.Now);
                Assert.True(r.Success, r.Message);
            }

            var slots = await app.SlotsAsync(id, day);
            Assert.Equal(6, slots.Count);   // 2 hours × three 20-minute slots
            Assert.All(slots, s => Assert.Contains(s.Start.Hour, new[] { 10, 16 }));
        }

        [Fact]
        public async Task Hours_with_bookings_cannot_be_closed()
        {
            var id = await NewDoctorAsync();
            var day = app.NextTestDay();
            var weekday = ClinicHours.DayOf(day);
            await using (var scope = app.Scope())
                Assert.True((await scope.Get<IScheduleService>().SaveAvailability(
                    new AvailabilityFormVM { DoctorId = id, Open = [$"{weekday}-11"], SlotMinutes = 20 }, DateTime.Now)).Success);

            var patient = await app.CreatePatientAsync();
            await app.BookAsync(patient.Id, id, day.AddHours(11));

            await using var s2 = app.Scope();
            var r = await s2.Get<IScheduleService>().SaveAvailability(new AvailabilityFormVM { DoctorId = id, Open = [], SlotMinutes = 20 }, DateTime.Now);
            Assert.False(r.Success);
            Assert.Contains("has booked appointments", r.Message);
        }

        [Fact]
        public async Task Next_free_slot_and_hours_are_reported_per_doctor()
        {
            var ayesha = await app.DoctorIdAsync("ayesha.khan");
            await using var scope = app.Scope();
            var svc = scope.Get<IScheduleService>();
            var next = await svc.NextFree([ayesha], DateTime.Now, 14);
            Assert.True(next.ContainsKey(ayesha));
            Assert.NotNull(next[ayesha]);
            var availability = await svc.Availability(ayesha, DateTime.Now, canEdit: true);
            Assert.NotNull(availability);
        }

        // ------------------------------------------------------------------ Screens

        [Fact]
        public async Task Admin_manages_doctors_and_specializations()
        {
            using var s = await WebSession.StaffAsync(app, "admin");
            await s.HtmlAsync("/doctor/index");
            await s.HtmlAsync("/doctor/create");
            await s.HtmlAsync($"/doctor/edit?id={await app.DoctorIdAsync("ayesha.khan")}");
            await s.HtmlAsync("/specialization/index");

            var name = "Test Http Spec " + Clinic.Letters(app.NextSerial());
            ResponseAssert.Redirects(await s.PostAsync("/specialization/add", "/specialization/index", ("name", name)), "/specialization/index");
            Assert.Contains(name, await s.HtmlAsync("/specialization/index"));
        }

        [Fact]
        public async Task Reception_sees_doctors_but_cannot_edit_them()
        {
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            await s.HtmlAsync("/doctor/index?spec=Cardiology");
            ResponseAssert.AccessDenied(await s.GetAsync("/doctor/create"));
            ResponseAssert.AccessDenied(await s.GetAsync("/specialization/index"));
        }

        [Fact]
        public async Task Doctors_edit_only_their_own_hours()
        {
            var own = await app.DoctorIdAsync("ayesha.khan");
            var other = await app.DoctorIdAsync("usman.tariq");
            using var s = await WebSession.StaffAsync(app, "ayesha.khan");
            ResponseAssert.Redirects(await s.GetAsync("/doctor/mine"), $"/doctor/index?id={own}");
            ResponseAssert.AccessDenied(await s.PostAsync("/doctor/availability", "/doctor/index",
                ("DoctorId", other.ToString()), ("SlotMinutes", "20"), ("Open", "1-9")));
        }
    }
}
