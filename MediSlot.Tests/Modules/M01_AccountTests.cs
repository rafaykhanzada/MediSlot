namespace MediSlot.Tests.Modules
{
    /// <summary>Sign-in, sign-out and the global "must be signed in" policy.</summary>
    [Collection(AppCollection.Name)]
    public class M01_AccountTests(MediSlotApp app)
    {
        [Fact]
        public async Task Login_page_is_public()
        {
            using var s = new WebSession(app);
            await s.HtmlAsync("/account/login");
            await s.HtmlAsync("/");
        }

        [Fact]
        public async Task Staff_sign_in_has_no_role_picker_and_links_to_the_patient_portal()
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync("/account/login");
            Assert.DoesNotContain("Sign in as", html);
            Assert.DoesNotContain("ms-roles", html);
            Assert.DoesNotContain("data-ms-role", html);
            Assert.Contains("href=\"/portal/login\"", html);
            await s.HtmlAsync("/portal/login");   // the patient sign-in has its own address
        }

        [Theory]
        [InlineData("/dashboard/index")]
        [InlineData("/patient/index")]
        [InlineData("/doctor/index")]
        [InlineData("/admin/index")]
        [InlineData("/appointment/calendar")]
        [InlineData("/billing/index")]
        [InlineData("/notification/index")]
        public async Task Anonymous_requests_are_sent_to_sign_in(string url)
        {
            using var s = new WebSession(app);
            ResponseAssert.SignInRequired(await s.GetAsync(url));
        }

        [Theory]
        [InlineData("admin")]
        [InlineData("admin@aims.local")]
        [InlineData("kashif.mahmood")]
        [InlineData("rabia.saleem")]
        [InlineData("asma.javed")]
        [InlineData("ayesha.khan")]
        [InlineData("bilal.hussain")]
        public async Task Staff_sign_in_lands_on_the_dashboard(string user)
        {
            using var s = new WebSession(app);
            ResponseAssert.Redirects(await s.LoginAsync(user, MediSlotApp.Password), "/Dashboard/Index");
        }

        [Fact]
        public async Task Wrong_password_is_refused()
        {
            using var s = new WebSession(app);
            var res = await s.LoginAsync("kashif.mahmood", "Wrong" + MediSlotApp.Password);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Contains("Invalid login attempt", await res.Content.ReadAsStringAsync());
            ResponseAssert.SignInRequired(await s.GetAsync("/dashboard/index"));
        }

        [Fact]
        public async Task Unknown_user_is_refused()
        {
            using var s = new WebSession(app);
            var res = await s.LoginAsync("nobody.here", MediSlotApp.Password);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Contains("Invalid Credentials", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Invited_staff_without_a_password_cannot_sign_in()
        {
            using var s = new WebSession(app);
            var res = await s.LoginAsync("owais.qureshi", MediSlotApp.Password);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }

        [Fact]
        public async Task Patient_account_on_staff_sign_in_goes_to_the_portal()
        {
            using var s = new WebSession(app);
            ResponseAssert.Redirects(await s.LoginAsync("mr-2025-01877", MediSlotApp.Password), "/portal/home");
        }

        [Fact]
        public async Task Return_url_is_honoured_only_when_local()
        {
            using var s = new WebSession(app);
            var res = await s.PostAsync("/account/login", "/account/login",
                ("UserName", "asma.javed"), ("Password", MediSlotApp.Password), ("ReturnUrl", "https://evil.example/phish"));
            ResponseAssert.Redirects(res, "/Dashboard/Index");

            using var s2 = new WebSession(app);
            res = await s2.PostAsync("/account/login", "/account/login",
                ("UserName", "asma.javed"), ("Password", MediSlotApp.Password), ("ReturnUrl", "/patient/index"));
            ResponseAssert.Redirects(res, "/patient/index");
        }

        [Fact]
        public async Task Logout_ends_the_session()
        {
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            await s.HtmlAsync("/dashboard/index");
            ResponseAssert.ToLoginPage(await s.PostAsync("/account/logout", "/dashboard/index"));
            ResponseAssert.SignInRequired(await s.GetAsync("/dashboard/index"));
        }

        [Fact]
        public async Task Unknown_page_shows_the_not_found_page()
        {
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var res = await s.GetAsync("/nope/nothing");
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        }
    }
}
