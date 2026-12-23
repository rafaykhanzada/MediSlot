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
        public async Task Bills_tab_lists_every_bill_on_the_account_including_old_ones()
        {
            var ahmed = await app.PatientIdByMrAsync("MR-2026-00412");
            await using var db = app.NewDbContext();
            var numbers = await db.Invoice.Where(i => i.PatientId == ahmed).Select(i => i.Number).ToListAsync();
            Assert.True(numbers.Count > 30, "the seed should give Ahmed more bills than the old 30-visit list showed");

            using var s = await WebSession.PatientAsync(app, AhmedCnic);
            var html = await s.HtmlAsync("/portal/bills");
            foreach (var n in numbers) Assert.Contains(n, html);
            Assert.DoesNotContain(await db.Invoice.Where(i => i.PatientId != ahmed).Select(i => i.Number).FirstAsync(), html);
        }

        [Fact]
        public async Task Every_unpaid_bill_can_be_opened_from_the_portal()
        {
            var ahmed = await app.PatientIdByMrAsync("MR-2026-00412");
            await using var db = app.NewDbContext();
            var due = await db.Invoice.Where(i => i.PatientId == ahmed && (i.Status == InvoiceStatus.Unpaid || i.Status == InvoiceStatus.Partial))
                .Select(i => i.Id).ToListAsync();

            using var s = await WebSession.PatientAsync(app, AhmedCnic);
            var bills = await s.HtmlAsync("/portal/bills");
            foreach (var id in due) Assert.Contains($"/portal/invoice?id={id}", bills);
        }

        [Fact]
        public async Task Patient_sees_own_visit_record_and_prescription_only()
        {
            var ahmed = await app.PatientIdByMrAsync("MR-2026-00412");
            await using var db = app.NewDbContext();
            var own = await db.VisitRecord.Where(r => r.Appointment!.PatientId == ahmed && r.Appointment.Status == AppointmentStatus.Completed && r.Medicines.Any())
                .Select(r => new { r.AppointmentId, Medicine = r.Medicines.OrderBy(m => m.Sort).Select(m => m.Name).First() }).FirstAsync();
            var other = await db.Appointment.Where(a => a.PatientId != ahmed && a.Status == AppointmentStatus.Completed).Select(a => a.Id).FirstAsync();

            using var s = await WebSession.PatientAsync(app, AhmedCnic);
            var html = await s.HtmlAsync($"/portal/visit?id={own.AppointmentId}");
            Assert.Contains("Prescription", html);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(own.Medicine), html);
            ResponseAssert.Redirects(await s.GetAsync($"/portal/visit?id={other}"), "/portal/visits");
        }

        [Fact]
        public async Task Profile_shows_the_patients_details()
        {
            using var s = await WebSession.PatientAsync(app, AhmedCnic);
            var html = await s.HtmlAsync("/portal/profile");
            Assert.Contains("MR-2026-00412", html);
            Assert.Contains("Change password", html);
        }

        [Fact]
        public async Task Patient_edits_own_contact_details()
        {
            var zainab = await app.PatientIdByMrAsync("MR-2025-01877");
            await using var db = app.NewDbContext();
            var before = await db.Patient.AsNoTracking().Where(p => p.Id == zainab).Select(p => new { p.Phone, p.Address, p.City, p.EmergencyContactName, p.EmergencyContactPhone, p.ReminderLanguage }).SingleAsync();

            using var s = await WebSession.PatientAsync(app, ZainabCnic);
            try
            {
                ResponseAssert.Redirects(await s.PostAsync("/portal/profile", "/portal/profile",
                    ("Phone", "0333 1112223"), ("Address", "Flat 5, Block 7"), ("City", "Karachi"),
                    ("EmergencyContactName", "Akram"), ("EmergencyContactPhone", "03001112223"), ("ReminderLanguage", "ur")), "/portal/profile");

                await using var check = app.NewDbContext();
                var after = await check.Patient.AsNoTracking().SingleAsync(p => p.Id == zainab);
                Assert.Equal("+92 333 1112223", after.Phone);
                Assert.Equal("Flat 5, Block 7", after.Address);
                Assert.Equal("+92 300 1112223", after.EmergencyContactPhone);
                Assert.Equal("ur", after.ReminderLanguage);
                Assert.Equal("+92 333 1112223", (await check.User.AsNoTracking().SingleAsync(u => u.Id == after.UserId)).PhoneNumber);
            }
            finally
            {
                await s.PostAsync("/portal/profile", "/portal/profile",
                    ("Phone", before.Phone), ("Address", before.Address), ("City", before.City),
                    ("EmergencyContactName", before.EmergencyContactName), ("EmergencyContactPhone", before.EmergencyContactPhone),
                    ("ReminderLanguage", before.ReminderLanguage));
            }
        }

        [Fact]
        public async Task Contact_edit_refuses_a_bad_number_or_another_patients_sign_in_number()
        {
            var zainab = await app.PatientIdByMrAsync("MR-2025-01877");
            using var s = await WebSession.PatientAsync(app, ZainabCnic);

            var bad = await s.PostAsync("/portal/profile", "/portal/profile", ("Phone", "12345"), ("ReminderLanguage", "en"));
            Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
            Assert.Contains("Pakistani mobile number", await bad.Content.ReadAsStringAsync());

            var taken = await s.PostAsync("/portal/profile", "/portal/profile", ("Phone", "+92 300 1234567"), ("ReminderLanguage", "en"));   // Ahmed's sign-in
            Assert.Contains("already used to sign in", await taken.Content.ReadAsStringAsync());

            await using var db = app.NewDbContext();
            Assert.Equal("+92 333 7788990", await db.Patient.Where(p => p.Id == zainab).Select(p => p.Phone).SingleAsync());
        }

        [Fact]
        public async Task Language_toggle_is_also_the_reminder_language()
        {
            var hira = await app.PatientIdByMrAsync("MR-2026-00208");
            using var s = await WebSession.PatientAsync(app, HiraMobile);
            await using var db = app.NewDbContext();
            ResponseAssert.Redirects(await s.GetAsync("/portal/lang?lang=ur&returnUrl=/portal/profile"), "/portal/profile");
            Assert.Equal("ur", await db.Patient.Where(p => p.Id == hira).Select(p => p.ReminderLanguage).SingleAsync());
            ResponseAssert.Redirects(await s.GetAsync("/portal/lang?lang=en&returnUrl=/portal/profile"), "/portal/profile");
            Assert.Equal("en", await db.Patient.Where(p => p.Id == hira).Select(p => p.ReminderLanguage).SingleAsync());
        }

        [Fact]
        public async Task Every_portal_screen_has_a_sign_out_button()
        {
            using var s = await WebSession.PatientAsync(app, AhmedCnic);
            foreach (var url in new[] { "/portal/home", "/portal/visits", "/portal/bills", "/portal/alerts", "/portal/profile", "/portal/book" })
                Assert.Contains("action=\"/portal/logout\"", await s.HtmlAsync(url));
            ResponseAssert.Redirects(await s.PostAsync("/portal/logout", "/portal/home"), "/portal/login");
            ResponseAssert.Redirects(await s.GetAsync("/portal/home"), "/portal/login");
        }

        [Fact]
        public async Task Password_change_needs_the_current_password_and_a_matching_confirmation()
        {
            using var s = await WebSession.PatientAsync(app, HiraMobile);
            var wrong = await s.PostAsync("/portal/password", "/portal/profile",
                ("Current", "Wrong" + MediSlotApp.Password), ("New", "Newpass1"), ("Confirm", "Newpass1"));
            Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
            Assert.Contains("isn&#x27;t your current password", await wrong.Content.ReadAsStringAsync());

            var mismatch = await s.PostAsync("/portal/password", "/portal/profile",
                ("Current", MediSlotApp.Password), ("New", "Newpass1"), ("Confirm", "Newpass2"));
            Assert.Contains("don&#x27;t match", await mismatch.Content.ReadAsStringAsync());

            // Change it and back again, so other tests keep signing in with the shared demo password.
            ResponseAssert.Redirects(await s.PostAsync("/portal/password", "/portal/profile",
                ("Current", MediSlotApp.Password), ("New", "Newpass1"), ("Confirm", "Newpass1")), "/portal/profile");
            ResponseAssert.Redirects(await s.PostAsync("/portal/password", "/portal/profile",
                ("Current", "Newpass1"), ("New", MediSlotApp.Password), ("Confirm", MediSlotApp.Password)), "/portal/profile");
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
