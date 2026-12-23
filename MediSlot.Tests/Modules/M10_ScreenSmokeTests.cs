namespace MediSlot.Tests.Modules
{
    /// <summary>
    /// Every screen, opened by every role, on the seeded data: 200 where the role may see it, otherwise the intended
    /// redirect. Ids in the URLs ({patient}, {doctor}, …) are filled in from the database at run time.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class M10_ScreenSmokeTests(MediSlotApp app)
    {
        private const string Ok = "200";
        private const string Denied = "denied";

        // (url, admin, reception, doctor) — "200", "denied", or a redirect prefix.
        public static TheoryData<string, string, string, string> Screens => new()
        {
            { "/dashboard/index", Ok, Ok, "/appointment/queue" },
            { "/dashboard/index?filter=waiting", Ok, Ok, "/appointment/queue" },
            { "/patient/index", Ok, Ok, Ok },
            { "/patient/index?q=ahmed&gender=M&visit=30d", Ok, Ok, Ok },
            { "/patient/create", Ok, Ok, Denied },
            { "/patient/edit?id={patient}", Ok, Ok, Denied },
            { "/patient/profile?id={patient}", Ok, Ok, Ok },
            { "/doctor/index", Ok, Ok, Ok },
            { "/doctor/index?spec=Cardiology&id={doctor}", Ok, Ok, Ok },
            { "/doctor/create", Ok, Denied, Denied },
            { "/doctor/edit?id={doctor}", Ok, Denied, Denied },
            { "/specialization/index", Ok, Denied, Denied },
            { "/admin/index", Ok, Denied, Denied },
            { "/admin/index?role=receptionist", Ok, Denied, Denied },
            { "/admin/edit?id={receptionist}", Ok, Denied, Denied },
            { "/appointment/book", Ok, Ok, Denied },
            { "/appointment/book?patientId={patient}&type=opd&step=3", Ok, Ok, Denied },
            { "/appointment/booked?id={appointment}", Ok, Ok, Denied },
            { "/appointment/details?id={appointment}", Ok, Ok, Ok },
            { "/appointment/calendar", Ok, Ok, Ok },
            { "/appointment/calendar?view=week", Ok, Ok, Ok },
            { "/appointment/queue?doctorId={doctor}", Ok, Ok, Ok },
            { "/billing/index", Ok, Ok, Denied },
            { "/billing/visit?appointmentId={appointment}", Ok, Ok, Ok },
            { "/billing/invoice?id={invoice}", Ok, Ok, Ok },
            { "/billing/visits", "/billing/index", "/billing/index", Ok },
            { "/notification/index", Ok, Ok, Ok },
            { "/notification/panel", Ok, Ok, Ok },
        };

        [Theory]
        [MemberData(nameof(Screens))]
        public async Task Screen_answers_as_intended_for_each_staff_role(string url, string admin, string reception, string doctor)
        {
            var resolved = await ResolveAsync(url);
            foreach (var (user, expected) in new[] { ("admin", admin), ("rabia.saleem", reception), ("ayesha.khan", doctor) })
            {
                using var s = await WebSession.StaffAsync(app, user);
                var res = await s.GetAsync(resolved);
                var body = await res.Content.ReadAsStringAsync();
                var because = $"{user} GET {resolved} → {(int)res.StatusCode} {res.Headers.Location}";
                switch (expected)
                {
                    case Ok:
                        Assert.True(res.StatusCode == HttpStatusCode.OK, because + Environment.NewLine + WebSession.Excerpt(body));
                        Assert.DoesNotContain("An unhandled exception occurred", body);
                        break;
                    case Denied:
                        Assert.True(res.Headers.Location?.OriginalString.Contains("/Account/AccessDenied", StringComparison.OrdinalIgnoreCase) == true, because);
                        break;
                    default:
                        Assert.True(res.Headers.Location?.OriginalString.StartsWith(expected, StringComparison.OrdinalIgnoreCase) == true, because);
                        break;
                }
            }
        }

        public static TheoryData<string> PortalScreens => new()
        {
            "/portal/home", "/portal/visits", "/portal/bills", "/portal/profile", "/portal/visit?id={ownVisit}", "/portal/alerts", "/portal/book", "/portal/book?type=fu&step=3", "/portal/invoice?id={ownInvoice}"
        };

        [Theory]
        [MemberData(nameof(PortalScreens))]
        public async Task Portal_screen_opens_for_the_patient(string url)
        {
            using var s = await WebSession.PatientAsync(app, "35202-1234567-1");
            var html = await s.HtmlAsync(await ResolveAsync(url));
            Assert.DoesNotContain("An unhandled exception occurred", html);
        }

        [Theory]
        [InlineData("/account/login")]
        [InlineData("/account/accessdenied")]
        [InlineData("/account/setpassword")]
        [InlineData("/portal/login")]
        [InlineData("/portal/setpassword")]
        public async Task Public_screen_opens_without_signing_in(string url)
        {
            using var s = new WebSession(app);
            await s.HtmlAsync(url);
        }

        [Fact]
        public async Task Not_found_page_answers_404_with_content()
        {
            using var s = new WebSession(app);
            var res = await s.GetAsync("/error/notfound");
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
            Assert.Contains("<html", await res.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Static_design_assets_are_served()
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync("/account/login");
            var assets = System.Text.RegularExpressions.Regex.Matches(html, "(?:href|src)=\"(/[^\"]+\\.(?:css|js))(?:\\?[^\"]*)?\"")
                .Select(m => m.Groups[1].Value).Distinct().ToList();
            Assert.NotEmpty(assets);
            foreach (var asset in assets)
                Assert.True((await s.GetAsync(asset)).StatusCode == HttpStatusCode.OK, asset);
        }

        private async Task<string> ResolveAsync(string url)
        {
            if (!url.Contains('{')) return url;
            await using var db = app.NewDbContext();
            var patient = await db.Patient.Where(p => p.MrNumber == "MR-2026-00412").Select(p => p.Id).SingleAsync();
            var doctorUser = await db.User.Where(u => u.UserName == "ayesha.khan").Select(u => u.Id).SingleAsync();
            var doctor = await db.Doctor.Where(d => d.UserId == doctorUser).Select(d => d.Id).SingleAsync();
            // A completed visit of Dr. Ayesha's with a bill: every billing and appointment screen has content.
            var invoice = await db.Invoice.Where(i => i.Appointment!.DoctorId == doctor && i.Appointment.Status == AppointmentStatus.Completed)
                .OrderByDescending(i => i.Id).Select(i => new { i.Id, i.AppointmentId }).FirstAsync();
            var ownInvoice = await db.Invoice.Where(i => i.PatientId == patient).Select(i => i.Id).FirstAsync();
            var ownVisit = await db.Appointment.Where(a => a.PatientId == patient && a.Status == AppointmentStatus.Completed).Select(a => a.Id).FirstAsync();
            var receptionist = await db.User.Where(u => u.UserName == "rabia.saleem").Select(u => u.Id).SingleAsync();
            return url.Replace("{patient}", patient.ToString())
                .Replace("{doctor}", doctor.ToString())
                .Replace("{appointment}", invoice.AppointmentId.ToString())
                .Replace("{invoice}", invoice.Id.ToString())
                .Replace("{ownInvoice}", ownInvoice.ToString())
                .Replace("{ownVisit}", ownVisit.ToString())
                .Replace("{receptionist}", receptionist);
        }
    }
}
