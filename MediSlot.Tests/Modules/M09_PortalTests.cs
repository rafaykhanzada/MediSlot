namespace MediSlot.Tests.Modules
{
    /// <summary>Module 8 — patient portal: sign-in by CNIC / mobile, access guard, own data only, booking and cancelling, invites.</summary>
    [Collection(AppCollection.Name)]
    public class M09_PortalTests(MediSlotApp app)
    {
        // Seeded portal patients (DemoDataSeeder.Portal): Ahmed Raza, Zainab Bibi, Hira Nawaz.
        private const string AhmedCnic = "35202-1234567-1";
        private const string ZainabCnic = "35201-7654321-2";
        private const string HiraMobile = "03029988776";

        private async Task<User?> FindAsync(string login)
        {
            await using var scope = app.Scope();
            return await scope.Get<IPortalService>().FindLoginAsync(login);
        }

        [Theory]
        [InlineData(AhmedCnic)]
        [InlineData("3520212345671")]
        [InlineData("+92 300 1234567")]
        [InlineData("03001234567")]
        public async Task Login_is_found_by_CNIC_or_mobile_in_any_format(string login)
        {
            var user = await FindAsync(login);
            Assert.Equal("mr-2026-00412", user?.UserName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("12345")]
        [InlineData("35202-5566778-3")]   // a patient without portal access
        [InlineData("+92 321 4567812")]   // a receptionist's mobile
        public async Task No_login_for_unknown_or_non_portal_numbers(string login)
        {
            Assert.Null(await FindAsync(login));
        }

        [Fact]
        public async Task Patient_signs_in_and_sees_home_visits_alerts_and_booking()
        {
            using var s = await WebSession.PatientAsync(app, AhmedCnic);
            Assert.Contains("Ahmed", await s.HtmlAsync("/portal/home"));
            await s.HtmlAsync("/portal/visits");
            await s.HtmlAsync("/portal/alerts");
            await s.HtmlAsync("/portal/alerts?tab=reminder&unread=true");
            await s.HtmlAsync("/portal/book");
            ResponseAssert.Redirects(await s.GetAsync("/portal/lang?lang=ur&returnUrl=/portal/home"), "/portal/home");
            await s.HtmlAsync("/portal/home");
        }

        [Fact]
        public async Task Wrong_password_is_refused()
        {
            using var s = new WebSession(app);
            var res = await s.PortalLoginAsync(ZainabCnic, "Not" + MediSlotApp.Password);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Contains("don&#x27;t match", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Staff_cannot_use_the_portal_sign_in()
        {
            using var s = new WebSession(app);
            Assert.Equal(HttpStatusCode.OK, (await s.PortalLoginAsync("+92 321 4567812", MediSlotApp.Password)).StatusCode);
        }

        [Fact]
        public async Task Portal_pages_need_a_signed_in_patient()
        {
            using (var anon = new WebSession(app))
                ResponseAssert.Redirects(await anon.GetAsync("/portal/home"), "/portal/login");
            using var staff = await WebSession.StaffAsync(app, "rabia.saleem");
            ResponseAssert.Redirects(await staff.GetAsync("/portal/home"), "/dashboard/index");
        }

        [Fact]
        public async Task Patients_cannot_open_staff_screens()
        {
            using var s = await WebSession.PatientAsync(app, ZainabCnic);
            ResponseAssert.Redirects(await s.GetAsync("/dashboard/index"), "/portal/home");
            foreach (var url in new[] { "/patient/index", "/appointment/calendar", "/billing/index", "/doctor/index", "/admin/index" })
                ResponseAssert.AccessDenied(await s.GetAsync(url));
        }

        [Fact]
        public async Task Patients_see_their_own_invoices_only()
        {
            var ahmed = await app.PatientIdByMrAsync("MR-2026-00412");
            await using var db = app.NewDbContext();
            var own = await db.Invoice.Where(i => i.PatientId == ahmed).Select(i => i.Id).FirstAsync();
            var other = await db.Invoice.Where(i => i.PatientId != ahmed).Select(i => i.Id).FirstAsync();

            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IPortalService>();
                Assert.True(await svc.OwnsInvoice(ahmed, own));
                Assert.False(await svc.OwnsInvoice(ahmed, other));
            }

            using var s = await WebSession.PatientAsync(app, AhmedCnic);
            await s.HtmlAsync($"/portal/invoice?id={own}");
            ResponseAssert.Redirects(await s.GetAsync($"/portal/invoice?id={other}"), "/portal/visits");
        }

        [Fact]
        public async Task Patient_books_and_cancels_from_the_portal()
        {
            var doctor = await app.DoctorIdAsync("fatima.malik");
            var (day, free) = await app.WorkingDayAsync(doctor);
            var zainab = await app.PatientIdByMrAsync("MR-2025-01877");

            using var s = await WebSession.PatientAsync(app, ZainabCnic);
            var review = $"/portal/book?doctorId={doctor}&date={day:yyyy-MM-dd}&time={free[0].Start:HH:mm}&step=5";
            var res = await s.PostAsync("/portal/book", review,
                ("DoctorId", doctor.ToString()), ("Type", "opd"), ("Start", free[0].Start.ToString("yyyy-MM-ddTHH:mm:ss")),
                ("PatientId", "1"));   // ignored: the portal always books for the signed-in patient
            ResponseAssert.Redirects(res, "/portal/home");

            int id;
            await using (var db = app.NewDbContext())
            {
                var appt = await db.Appointment.SingleAsync(a => a.DoctorId == doctor && a.Start == free[0].Start && a.Status != AppointmentStatus.Cancelled);
                Assert.Equal(zainab, appt.PatientId);
                Assert.Equal("portal", appt.Source);
                Assert.Equal(AppointmentStatus.Requested, appt.Status);
                id = appt.Id;
            }

            res = await s.PostAsync("/portal/cancel", "/portal/home", ("id", id.ToString()), ("seen", AppointmentStatus.Requested));
            ResponseAssert.Redirects(res, "/portal/home");
            Assert.Equal(AppointmentStatus.Cancelled, (await app.AppointmentAsync(id)).Status);
        }

        [Fact]
        public async Task A_patient_cannot_cancel_someone_elses_appointment()
        {
            var appt = await app.NewAppointmentAsync();
            using var s = await WebSession.PatientAsync(app, ZainabCnic);
            await s.PostAsync("/portal/cancel", "/portal/home", ("id", appt.Id.ToString()), ("seen", AppointmentStatus.Requested));
            Assert.Equal(AppointmentStatus.Requested, (await app.AppointmentAsync(appt.Id)).Status);
        }

        [Fact]
        public async Task Front_desk_invites_a_patient_who_then_signs_in_with_their_mobile()
        {
            var p = await app.CreatePatientAsync("F", 40);
            await using (var scope = app.Scope())
                Assert.Equal("none", (await scope.Get<IPortalService>().Access(p.Id)).State);

            using (var desk = await WebSession.StaffAsync(app, "rabia.saleem"))
            {
                var res = await desk.PostAsync($"/patient/portalinvite?id={p.Id}", $"/patient/profile?id={p.Id}");
                ResponseAssert.Redirects(res, $"/patient/profile?id={p.Id}");
            }

            PortalInviteVM invite;
            await using (var scope = app.Scope())
            {
                var r = await scope.Get<IPortalService>().Invite(p.Id);   // a fresh link for the test to follow
                Assert.True(r.Success, r.Message);
                invite = Assert.IsType<PortalInviteVM>(r.Data);
            }

            using var s = new WebSession(app);
            var link = $"/portal/setpassword?userId={invite.UserId}&token={Uri.EscapeDataString(invite.Token)}";
            var set = await s.PostAsync("/portal/setpassword", link,
                ("UserId", invite.UserId), ("Token", invite.Token), ("Password", MediSlotApp.Password), ("ConfirmPassword", MediSlotApp.Password));
            ResponseAssert.Redirects(set, "/portal/login");

            var mobile = "0" + p.Phone.Replace("+92", "").Replace(" ", "");
            using var patient = await WebSession.PatientAsync(app, mobile);
            Assert.Contains(p.FullName.Split(' ')[0], await patient.HtmlAsync("/portal/home"));
        }

        [Fact]
        public async Task Seeded_portal_patient_has_mobile_login_too()
        {
            using var s = await WebSession.PatientAsync(app, HiraMobile);
            await s.HtmlAsync("/portal/visits");
        }
    }
}
