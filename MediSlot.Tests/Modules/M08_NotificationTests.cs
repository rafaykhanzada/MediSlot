namespace MediSlot.Tests.Modules
{
    /// <summary>Module 7 — notifications: events, scopes per role, unread counts, read state, reminder worker.</summary>
    [Collection(AppCollection.Name)]
    public class M08_NotificationTests(MediSlotApp app)
    {
        private async Task<List<Notification>> ForAppointmentAsync(int id)
        {
            await using var db = app.NewDbContext();
            return await db.Notification.Where(n => n.AppointmentId == id).OrderBy(n => n.Id).ToListAsync();
        }

        [Fact]
        public async Task Booking_and_each_status_change_create_notifications()
        {
            var appt = await app.NewAppointmentAsync();
            var afterBooking = (await ForAppointmentAsync(appt.Id)).Count;
            Assert.True(afterBooking > 0, "booking should notify");

            await app.WalkAsync(appt, AppointmentStatus.Confirmed);
            var afterConfirm = (await ForAppointmentAsync(appt.Id)).Count;
            Assert.True(afterConfirm > afterBooking, "confirmation should notify");

            await app.WalkAsync(appt, AppointmentStatus.Cancelled);
            Assert.True((await ForAppointmentAsync(appt.Id)).Count > afterConfirm, "cancellation should notify");
        }

        [Fact]
        public async Task Collecting_a_payment_creates_a_notification()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn);
            var invoice = (await app.InvoiceForAsync(appt.Id))!;
            await using (var db = app.NewDbContext())
            {
                var extra = await db.ServiceItem.Where(s => s.IsActive).Select(s => s.Id).FirstAsync();
                await using var scope = app.Scope();
                Assert.True((await scope.Get<IBillingService>().SetExtras(new ExtrasFormVM { InvoiceId = invoice.Id, Items = [extra] })).Success);
            }
            invoice = (await app.InvoiceForAsync(appt.Id))!;
            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IBillingService>();
                svc.UserId = await app.UserIdAsync("rabia.saleem");
                var r = await svc.Pay(new PayFormVM { InvoiceId = invoice.Id, Method = "card", RowVersion = invoice.RowVersion }, DateTime.Now);
                Assert.True(r.Success, r.Message);
            }
            await using var db2 = app.NewDbContext();
            Assert.True(await db2.Notification.AnyAsync(n => n.InvoiceId == invoice.Id), "payment at the desk should notify");
        }

        [Fact]
        public async Task Scope_follows_the_role()
        {
            await using var scope = app.Scope();
            var svc = scope.Get<INotificationService>();
            Assert.True((await svc.ScopeAsync(await app.UserIdAsync("rabia.saleem"), [ApplicationRole.Receptionist])).All);
            Assert.True((await svc.ScopeAsync(await app.AdminIdAsync(), [ApplicationRole.Admin])).All);

            var doctor = await svc.ScopeAsync(await app.UserIdAsync("ayesha.khan"), [ApplicationRole.Doctor]);
            Assert.Equal(await app.DoctorIdAsync("ayesha.khan"), doctor.DoctorId);
            Assert.False(doctor.All);

            var patient = await svc.ScopeAsync(await app.UserIdAsync("mr-2026-00412"), [ApplicationRole.Patient]);
            Assert.Equal(await app.PatientIdByMrAsync("MR-2026-00412"), patient.PatientId);

            Assert.True((await svc.ScopeAsync(null, [])).IsNone);
        }

        [Fact]
        public async Task A_doctor_only_sees_their_own_notifications()
        {
            var doctorUser = await app.UserIdAsync("usman.tariq");
            var doctorId = await app.DoctorIdAsync("usman.tariq");
            await using var scope = app.Scope();
            var list = await scope.Get<INotificationService>().List(doctorUser, new NotificationScope(false, doctorId, null), new NotificationFilterVM(), DateTime.Now);
            var ids = list.Items.Where(i => i.AppointmentId != null).Select(i => i.AppointmentId!.Value).ToList();
            await using var db = app.NewDbContext();
            var others = await db.Appointment.CountAsync(a => ids.Contains(a.Id) && a.DoctorId != doctorId);
            Assert.Equal(0, others);
        }

        [Fact]
        public async Task Mark_all_read_then_toggle_one_back_to_unread()
        {
            // A fresh staff account has every notification unread.
            var userId = await NewReceptionistIdAsync();
            var all = new NotificationScope(true, null, null);
            await app.NewAppointmentAsync();   // make sure there is something recent

            await using (var scope = app.Scope())
                Assert.True(await scope.Get<INotificationService>().UnreadCount(userId, all, DateTime.Now) > 0);

            await using (var scope = app.Scope())
                Assert.True(await scope.Get<INotificationService>().MarkAllRead(userId, all, DateTime.Now) > 0);
            await using (var scope = app.Scope())
                Assert.Equal(0, await scope.Get<INotificationService>().UnreadCount(userId, all, DateTime.Now));

            int first;
            await using (var scope = app.Scope())
                first = (await scope.Get<INotificationService>().List(userId, all, new NotificationFilterVM(), DateTime.Now)).Items.First().Id;
            await using (var scope = app.Scope())
                Assert.True(await scope.Get<INotificationService>().ToggleRead(first, userId, all, DateTime.Now));
            await using (var scope = app.Scope())
                Assert.Equal(1, await scope.Get<INotificationService>().UnreadCount(userId, all, DateTime.Now));
        }

        [Fact]
        public async Task Unread_filter_returns_only_unread_items()
        {
            var userId = await NewReceptionistIdAsync();
            await using var scope = app.Scope();
            var list = await scope.Get<INotificationService>().List(userId, new NotificationScope(true, null, null), new NotificationFilterVM { Unread = true }, DateTime.Now);
            Assert.All(list.Items, i => Assert.True(i.Unread));
        }

        [Fact]
        public async Task Reminders_are_sent_once()
        {
            // An appointment one hour ahead of a chosen "now", with reminders on, gets its 1-hour reminder exactly once.
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Confirmed);
            var now = appt.Start.AddMinutes(-55);

            int first, second;
            await using (var scope = app.Scope())
                first = await scope.Get<INotificationService>().SendDueRemindersAsync(now);
            await using (var scope = app.Scope())
                second = await scope.Get<INotificationService>().SendDueRemindersAsync(now);

            Assert.True(first >= 1, "the 1-hour reminder should be created");
            Assert.Equal(0, second);
            var reminders = (await ForAppointmentAsync(appt.Id)).Where(n => n.Type == NotificationType.Reminder).ToList();
            Assert.NotEmpty(reminders);
        }

        // ------------------------------------------------------------------ Screens

        [Fact]
        public async Task Notification_page_panel_and_read_all_work_for_each_staff_role()
        {
            foreach (var user in new[] { "admin", "rabia.saleem", "ayesha.khan" })
            {
                using var s = await WebSession.StaffAsync(app, user);
                await s.HtmlAsync("/notification/index");
                await s.HtmlAsync("/notification/index?tab=reminder&unread=true");
                await s.HtmlAsync("/notification/panel");
                var res = await s.PostAsync("/notification/readall", "/notification/index", ("returnUrl", "/notification/index"));
                ResponseAssert.Redirects(res, "/notification/index");
            }
        }

        private async Task<string> NewReceptionistIdAsync()
        {
            var n = app.NextSerial();
            await using var scope = app.Scope();
            var svc = scope.Get<IStaffService>();
            svc.UserId = await app.AdminIdAsync();
            var r = await svc.Invite(new StaffFormVM { Role = "receptionist", FullName = $"Notify Tester {Clinic.Letters(n)}", Email = $"notify{n}@aims.edu.pk" });
            Assert.True(r.Success, r.Message);
            return Assert.IsType<StaffInviteVM>(r.Data).UserId;
        }
    }
}
