using Core.Contants;

namespace MediSlot.Tests.Modules
{
    /// <summary>
    /// The redesigned toasts (Design system › Toasts, Appointment artboard) and notification panel
    /// (Notifications artboard): title + body + reference line + actions, tones, and the grouped panel.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class M13_ToastAndPanelTests(MediSlotApp app)
    {
        [Theory]
        [InlineData("Checked in. Ahmed Raza is #2 in Dr. Ayesha Khan's queue.", "Checked in", "Ahmed Raza is #2 in Dr. Ayesha Khan's queue.")]
        [InlineData("Dr. Ayesha Khan is on leave.", "Dr. Ayesha Khan is on leave", null)]
        [InlineData("Appointment booked.", "Appointment booked", null)]
        [InlineData("Invalid Credentials", "Invalid Credentials", null)]
        public void Old_one_line_messages_split_into_title_and_body(string message, string title, string? body)
        {
            var (t, b) = Alert.Split(message);
            Assert.Equal(title, t);
            Assert.Equal(body, b);
        }

        private async Task<(string Code, string Patient)> RefAsync(int appointmentId)
        {
            await using var db = app.NewDbContext();
            var a = await db.Appointment.Where(x => x.Id == appointmentId).Select(x => new { x.Number, x.Patient!.FullName }).SingleAsync();
            return ($"APT-{a.Number}", a.FullName);
        }

        [Fact]
        public async Task Confirming_shows_a_success_toast_with_the_reference_and_the_notifications_action()
        {
            var appt = await app.NewAppointmentAsync();
            var (code, patient) = await RefAsync(appt.Id);
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var page = $"/appointment/details?id={appt.Id}";
            await s.PostAsync("/appointment/transition", page,
                ("Id", appt.Id.ToString()), ("To", AppointmentStatus.Confirmed), ("Seen", AppointmentStatus.Requested), ("ReturnUrl", page));

            var html = WebUtility.HtmlDecode(await s.HtmlAsync(page));
            Assert.Contains("class=\"ms-toast ms-toast--success\" role=\"status\"", html);
            Assert.Contains("data-ms-timed=\"true\"", html);
            Assert.Contains("<strong class=\"ms-toast__title\">Appointment confirmed</strong>", html);
            Assert.Contains("<span class=\"ms-toast__time\">Just now</span>", html);
            Assert.Contains("Reminders scheduled for", html);
            Assert.Contains($"{code} · {patient}", html);
            Assert.Contains("data-ms-drawer-open=\"/notification/panel\">View notifications</a>", html);
            Assert.Contains("class=\"ms-toast__fill\"", html);
        }

        [Fact]
        public async Task Cancelling_uses_the_info_tone()
        {
            var appt = await app.NewAppointmentAsync();
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var page = $"/appointment/details?id={appt.Id}";
            await s.PostAsync("/appointment/transition", page,
                ("Id", appt.Id.ToString()), ("To", AppointmentStatus.Cancelled), ("Seen", AppointmentStatus.Requested),
                ("Reason", "Patient request"), ("ReturnUrl", page));
            Assert.Equal(AppointmentStatus.Cancelled, (await app.AppointmentAsync(appt.Id)).Status);

            var html = await s.HtmlAsync(page);
            Assert.Contains("class=\"ms-toast ms-toast--info\" role=\"status\"", html);
            Assert.Contains("<strong class=\"ms-toast__title\">Appointment cancelled</strong>", html);
        }

        [Fact]
        public async Task Reloading_after_a_blocked_action_shows_an_error_that_stays()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Cancelled);
            var (code, patient) = await RefAsync(appt.Id);
            using var s = await WebSession.StaffAsync(app, "asma.javed");

            var html = WebUtility.HtmlDecode(await s.HtmlAsync($"/appointment/details?id={appt.Id}&blocked={AppointmentStatus.Completed}"));
            Assert.Contains("class=\"ms-toast ms-toast--danger\" role=\"alert\"", html);
            Assert.Contains("Cannot complete a Cancelled appointment", html);
            Assert.Contains("This appointment was cancelled on another screen. The page now shows its latest status.", html);
            Assert.Contains($"{code} · {patient} · No changes were saved", html);
            Assert.DoesNotContain("ms-toast__fill", html);                       // errors are not timed
            Assert.Contains("aria-label=\"Dismiss notification\"", html);
        }

        [Fact]
        public async Task The_blocked_dialog_reload_link_names_the_attempted_action()
        {
            var appt = await app.NewAppointmentAsync();
            await app.WalkAsync(appt, AppointmentStatus.Cancelled);
            using var s = await WebSession.StaffAsync(app, "asma.javed");
            var page = $"/appointment/details?id={appt.Id}";
            var res = await s.PostAsync("/appointment/transition", page,
                ("Id", appt.Id.ToString()), ("To", AppointmentStatus.Confirmed), ("Seen", AppointmentStatus.Requested), ("ReturnUrl", page));
            Assert.Contains($"blocked={AppointmentStatus.Confirmed}", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Panel_groups_new_and_earlier_with_actions_and_delivery()
        {
            using var s = await WebSession.StaffAsync(app, "admin");
            var html = WebUtility.HtmlDecode(await s.HtmlAsync("/notification/panel"));
            Assert.Contains("<h1 id=\"nc-h\" class=\"ms-nc__title\" tabindex=\"-1\">Notifications</h1>", html);
            Assert.Contains("Reminders and status changes · Today,", html);
            Assert.Matches(@"class=""ms-nc__new ms-num"">\d+ new<", html);
            Assert.Contains("<h2 class=\"ms-nc__group\">New</h2>", html);
            Assert.Contains("Mark all as read", html);
            Assert.Contains("role=\"switch\"", html);
            Assert.Contains(">Mark as read</button>", html);
            Assert.Matches(@">(Delivered|Seen)</span>", html);
            Assert.Contains("class=\"ms-nc__link\">View appointment</a>", html);
            Assert.Contains("aria-label=\"Close notifications\"", html);
            Assert.Contains("href=\"/docs/guides/notifications\"", html);

            // After "Mark all as read" everything moves to the Earlier group.
            await s.PostAsync("/notification/readall", "/notification/index", ("returnUrl", "/notification/index"));
            html = await s.HtmlAsync("/notification/index");
            Assert.DoesNotContain("<h2 class=\"ms-nc__group\">New</h2>", html);
            Assert.Contains(">Mark as unread</button>", html);
            Assert.Contains("disabled=\"disabled\"", html);
        }

        [Fact]
        public async Task Toasts_render_on_pages_without_the_top_bar()
        {
            using var s = new WebSession(app);
            var res = await s.PostAsync("/account/login", "/account/login", ("UserName", "nobody.here"), ("Password", "Wrong1"));
            var html = await res.Content.ReadAsStringAsync();
            Assert.Contains("class=\"ms-toast ms-toast--danger\" role=\"alert\"", html);
            Assert.Contains("<strong class=\"ms-toast__title\">Invalid Credentials</strong>", html);
        }
    }
}
