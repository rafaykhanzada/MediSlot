namespace MediSlot.Tests.Modules
{
    /// <summary>Module 5 — appointment lifecycle (transition table, rules, stale guard, roles), reschedule, calendar, queue, dashboard.</summary>
    [Collection(AppCollection.Name)]
    public class M06_AppointmentLifecycleTests(MediSlotApp app)
    {
        [Fact]
        public async Task Happy_path_requested_to_completed_stamps_every_step()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, AppointmentStatus.InConsultation, AppointmentStatus.Completed);

            var done = await app.AppointmentAsync(appt.Id);
            Assert.Equal(AppointmentStatus.Completed, done.Status);
            Assert.NotNull(done.ConfirmedAt);
            Assert.NotNull(done.CheckedInAt);
            Assert.NotNull(done.ConsultStartedAt);
            Assert.NotNull(done.CompletedAt);
            Assert.Equal(1, done.QueueNumber);
            Assert.Equal(5, done.Events.Count);   // requested + 4 moves
        }

        [Theory]
        [InlineData(AppointmentStatus.CheckedIn)]
        [InlineData(AppointmentStatus.InConsultation)]
        [InlineData(AppointmentStatus.Completed)]
        [InlineData(AppointmentStatus.NoShow)]
        public async Task Moves_not_in_the_transition_table_are_refused(string to)
        {
            var appt = await app.NewAppointmentAsync();
            var r = await app.MoveAsync(appt.Id, to, appt.Start.AddMinutes(20));
            Assert.False(r.Success);
            Assert.StartsWith("Cannot", r.Message);
            Assert.Equal(AppointmentStatus.Requested, (await app.AppointmentAsync(appt.Id)).Status);
        }

        [Fact]
        public async Task Final_statuses_allow_no_further_moves()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Cancelled);
            foreach (var to in Core.Domain.States.AppointmentStates.All.Select(s => s.Key))
                Assert.False((await app.MoveAsync(appt.Id, to, appt.Start)).Success, $"cancelled → {to}");
        }

        [Fact]
        public async Task Unknown_status_is_refused()
        {
            var appt = await app.NewAppointmentAsync();
            Assert.Equal("Unknown status.", (await app.MoveAsync(appt.Id, "teleported", appt.Start)).Message);
        }

        [Fact]
        public async Task Check_in_only_on_the_day_of_the_appointment()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Confirmed);
            var early = await app.MoveAsync(appt.Id, AppointmentStatus.CheckedIn, appt.Start.AddDays(-1));
            Assert.False(early.Success);
            Assert.Contains("Check-in opens on the day", early.Message);
            var late = await app.MoveAsync(appt.Id, AppointmentStatus.CheckedIn, appt.Start.AddDays(1));
            Assert.False(late.Success);
        }

        [Fact]
        public async Task Confirm_is_refused_once_the_time_has_passed()
        {
            var appt = await app.NewAppointmentAsync();
            var r = await app.MoveAsync(appt.Id, AppointmentStatus.Confirmed, appt.End.AddMinutes(1));
            Assert.False(r.Success);
            Assert.Contains("time has passed", r.Message);
        }

        [Fact]
        public async Task No_show_only_after_the_15_minute_grace_period()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Confirmed);
            var early = await app.MoveAsync(appt.Id, AppointmentStatus.NoShow, appt.Start.AddMinutes(10));
            Assert.False(early.Success);
            Assert.Contains("grace period", early.Message);
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.NoShow, appt.Start.AddMinutes(16))).Success);
        }

        [Fact]
        public async Task Cancelling_needs_a_reason_and_releases_the_slot()
        {
            var appt = await app.NewAppointmentAsync();
            var noReason = await app.MoveAsync(appt.Id, AppointmentStatus.Cancelled, DateTime.Now);
            Assert.False(noReason.Success);
            Assert.Contains("reason", noReason.Message);

            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.Cancelled, DateTime.Now, reason: "Doctor unavailable")).Success);
            var cancelled = await app.AppointmentAsync(appt.Id);
            Assert.Equal("Doctor unavailable", cancelled.CancelReason);
            Assert.Contains(await app.SlotsAsync(appt.DoctorId, appt.Start.Date), s => s.Start == appt.Start && s.State == "free");
        }

        [Fact]
        public async Task Stale_page_changes_nothing_and_logs_the_rejected_attempt()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Cancelled);   // someone else cancelled it

            // Our page still showed "requested" and we try to confirm.
            var r = await app.MoveAsync(appt.Id, AppointmentStatus.Confirmed, DateTime.Now, seen: AppointmentStatus.Requested);
            Assert.False(r.Success);
            Assert.Equal(AppointmentService.Stale, r.Message);
            var blocked = Assert.IsType<BlockedTransitionVM>(r.Data);
            Assert.Equal(AppointmentStatus.Cancelled, blocked.Current);
            Assert.Equal(AppointmentStatus.Requested, blocked.Seen);

            var after = await app.AppointmentAsync(appt.Id);
            Assert.Equal(AppointmentStatus.Cancelled, after.Status);
            Assert.Contains(after.Events, e => e.ToStatus == "rejected");
        }

        [Fact]
        public async Task Doctors_only_start_complete_or_no_show_their_own_patients()
        {
            var appt = await app.NewAppointmentAsync();
            var ayesha = new ActorScope(false, appt.DoctorId);   // the appointment's own doctor
            var usman = new ActorScope(false, await app.DoctorIdAsync("usman.tariq"));

            Assert.False((await app.MoveAsync(appt.Id, AppointmentStatus.Confirmed, DateTime.Now, ayesha)).Success);
            await app.WalkAsync(appt, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn);
            Assert.False((await app.MoveAsync(appt.Id, AppointmentStatus.InConsultation, appt.Start, usman)).Success);
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.InConsultation, appt.Start, ayesha)).Success);
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.Completed, appt.Start.AddMinutes(20), ayesha)).Success);
        }

        [Fact]
        public async Task A_doctor_has_one_patient_in_consultation_at_a_time()
        {
            var doctorId = await app.NewDoctorAsync();
            var (_, free) = await app.WorkingDayAsync(doctorId);
            var a = await app.AppointmentAsync(await app.BookAsync((await app.CreatePatientAsync()).Id, doctorId, free[0].Start));
            var b = await app.AppointmentAsync(await app.BookAsync((await app.CreatePatientAsync()).Id, doctorId, free[1].Start));
            await app.WalkAsync(a, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, AppointmentStatus.InConsultation);
            await app.WalkAsync(b, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn);

            var r = await app.MoveAsync(b.Id, AppointmentStatus.InConsultation, b.Start);
            Assert.False(r.Success);
            Assert.Contains("Finish the current visit", r.Message);
        }

        [Fact]
        public async Task Patients_cancel_only_their_own_appointments_before_check_in()
        {
            var appt = await app.NewAppointmentAsync();
            var stranger = await app.CreatePatientAsync();
            Assert.False((await app.MoveAsync(appt.Id, AppointmentStatus.Cancelled, DateTime.Now, new ActorScope(false, null, stranger.Id), reason: "x")).Success);
            Assert.False((await app.MoveAsync(appt.Id, AppointmentStatus.Confirmed, DateTime.Now, new ActorScope(false, null, appt.PatientId))).Success);
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.Cancelled, DateTime.Now, new ActorScope(false, null, appt.PatientId), reason: "Patient request")).Success);
        }

        [Fact]
        public async Task Nobody_without_a_scope_can_change_appointments()
        {
            var appt = await app.NewAppointmentAsync();
            var r = await app.MoveAsync(appt.Id, AppointmentStatus.Confirmed, DateTime.Now, new ActorScope(false, null));
            Assert.False(r.Success);
        }

        [Fact]
        public async Task Reschedule_moves_to_another_free_slot_and_frees_the_old_one()
        {
            var appt = await app.NewAppointmentAsync(slotIndex: 0);
            var target = (await app.SlotsAsync(appt.DoctorId, appt.Start.Date)).First(s => s.State == "free" && s.Start > appt.Start);

            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IAppointmentService>();
                svc.UserId = await app.AdminIdAsync();
                var r = await svc.Reschedule(new RescheduleFormVM { Id = appt.Id, Start = target.Start, Seen = appt.Status }, Clinic.FrontDesk, DateTime.Now);
                Assert.True(r.Success, r.Message);
            }
            var moved = await app.AppointmentAsync(appt.Id);
            Assert.Equal(target.Start, moved.Start);
            Assert.Contains(await app.SlotsAsync(appt.DoctorId, appt.Start.Date), s => s.Start == appt.Start && s.State == "free");
        }

        [Fact]
        public async Task Only_reception_can_reschedule()
        {
            var appt = await app.NewAppointmentAsync();
            await using var scope = app.Scope();
            var r = await scope.Get<IAppointmentService>().Reschedule(
                new RescheduleFormVM { Id = appt.Id, Start = appt.Start.AddHours(1), Seen = appt.Status }, new ActorScope(false, appt.DoctorId), DateTime.Now);
            Assert.False(r.Success);
        }

        [Fact]
        public async Task Detail_shows_status_log_and_patient()
        {
            var appt = await app.NewAppointmentAsync();
            await using var scope = app.Scope();
            var vm = await scope.Get<IAppointmentService>().Detail(appt.Id, DateTime.Now);
            Assert.NotNull(vm);
            Assert.Equal(AppointmentStatus.Requested, vm!.Status);
            Assert.Equal(appt.PatientId, vm.PatientId);
        }

        [Fact]
        public async Task Queue_lists_checked_in_patients_with_emergencies_first()
        {
            var doctorId = await app.DoctorIdAsync("bilal.hussain");
            var (day, free) = await app.WorkingDayAsync(doctorId);
            var opd = await app.AppointmentAsync(await app.BookAsync((await app.CreatePatientAsync()).Id, doctorId, free[0].Start));
            var emg = await app.AppointmentAsync(await app.BookAsync((await app.CreatePatientAsync()).Id, doctorId, free[2].Start, AppointmentType.Emergency));
            await app.WalkAsync(opd, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn);
            await app.WalkAsync(emg, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn);

            var now = free[2].Start;
            await using var scope = app.Scope();
            var svc = scope.Get<IAppointmentService>();
            var queue = await svc.Queue(doctorId, now);
            Assert.NotNull(queue);
            Assert.Equal(new[] { emg.Id, opd.Id }, queue!.Waiting.Select(w => w.Id).ToArray());
            Assert.Equal(2, await svc.WaitingCount(doctorId, now));
        }

        [Fact]
        public async Task Calendar_day_and_week_views_include_the_appointment()
        {
            var appt = await app.NewAppointmentAsync();
            await using var scope = app.Scope();
            var svc = scope.Get<IAppointmentService>();
            var day = await svc.Calendar(appt.Start.Date, "day", null, DateTime.Now);
            Assert.Equal("day", day.View);
            Assert.NotEmpty(day.Columns);
            var week = await svc.Calendar(appt.Start.Date, "week", null, DateTime.Now);
            Assert.Equal("week", week.View);
            Assert.NotEmpty(week.Week);
            var mine = await svc.Calendar(appt.Start.Date, "day", appt.DoctorId, DateTime.Now);
            Assert.Single(mine.Columns);
        }

        [Fact]
        public async Task Dashboard_counts_the_days_appointments()
        {
            var appt = await app.NewAppointmentAsync();
            await using var scope = app.Scope();
            var vm = await scope.Get<IAppointmentService>().Dashboard(null, appt.Start.AddMinutes(-30));
            Assert.True(vm.Total >= 1);
            Assert.Contains(vm.Rows, r => r.Id == appt.Id);
        }

        // ------------------------------------------------------------------ Screens

        [Fact]
        public async Task Reception_confirms_from_the_detail_page()
        {
            var appt = await app.NewAppointmentAsync();
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var page = $"/appointment/details?id={appt.Id}";
            var res = await s.PostAsync("/appointment/transition", page,
                ("Id", appt.Id.ToString()), ("To", AppointmentStatus.Confirmed), ("Seen", AppointmentStatus.Requested), ("ReturnUrl", page));
            ResponseAssert.Redirects(res, page);
            Assert.Equal(AppointmentStatus.Confirmed, (await app.AppointmentAsync(appt.Id)).Status);
        }

        [Fact]
        public async Task Stale_post_from_the_detail_page_answers_409_with_the_blocked_dialog()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Cancelled);
            using var s = await WebSession.StaffAsync(app, "asma.javed");
            var page = $"/appointment/details?id={appt.Id}";
            var res = await s.PostAsync("/appointment/transition", page,
                ("Id", appt.Id.ToString()), ("To", AppointmentStatus.Confirmed), ("Seen", AppointmentStatus.Requested), ("ReturnUrl", page));
            Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
            Assert.Contains("Transition blocked", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Doctor_cannot_confirm_through_the_screen()
        {
            var appt = await app.NewAppointmentAsync("ayesha.khan");
            using var s = await WebSession.StaffAsync(app, "ayesha.khan");
            var page = $"/appointment/details?id={appt.Id}";
            await s.PostAsync("/appointment/transition", page,
                ("Id", appt.Id.ToString()), ("To", AppointmentStatus.Confirmed), ("Seen", AppointmentStatus.Requested), ("ReturnUrl", page));
            Assert.Equal(AppointmentStatus.Requested, (await app.AppointmentAsync(appt.Id)).Status);
        }
    }
}
