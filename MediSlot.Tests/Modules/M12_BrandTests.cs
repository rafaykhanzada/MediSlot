using Core.Utils;

namespace MediSlot.Tests.Modules
{
    /// <summary>The institute's name (AIMS — Advanced Institute of Medical Sciences) everywhere the design shows it.</summary>
    [Collection(AppCollection.Name)]
    public class M12_BrandTests(MediSlotApp app)
    {
        private const string Short = "AIMS";
        private const string Full = "Advanced Institute of Medical Sciences";

        [Fact]
        public void Names_come_from_configuration()
        {
            Assert.Equal(Short, Brand.Short);
            Assert.Equal(Full, Brand.Name);
            Assert.Equal("ایڈوانسڈ انسٹی ٹیوٹ آف میڈیکل سائنسز", Brand.NameUrdu);
            Assert.Equal("Karachi", Brand.City);
        }

        [Fact]
        public async Task Sign_in_page_shows_both_names()
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync("/account/login");
            Assert.Contains($"<div class=\"ms-login__wordmark\">{Short}</div>", html);
            Assert.Contains($"<div class=\"ms-login__fullname\">{Full}</div>", html);
            Assert.Contains($"Sign in to {Short}", html);
            Assert.Contains($"{Full} · Karachi", html);
            Assert.Contains($"— {Short}</title>", html);
        }

        [Fact]
        public async Task Staff_shell_shows_the_wordmark_and_full_name()
        {
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var html = await s.HtmlAsync("/dashboard/index");
            Assert.Contains($"<span class=\"ms-side__title\">{Short}</span>", html);
            Assert.Contains($"<span class=\"ms-side__clinic\">{Full}</span>", html);
            Assert.Contains($"— {Short}</title>", html);
        }

        [Fact]
        public async Task Portal_shows_the_wordmark()
        {
            using var s = await WebSession.PatientAsync(app, "35202-1234567-1");
            var html = await s.HtmlAsync("/portal/home");
            Assert.Contains($"</span>{Short}</span>", html);
            Assert.Contains($"— {Short}</title>", html);
        }

        [Fact]
        public async Task Invoice_has_the_full_name_in_english_and_urdu()
        {
            await using var db = app.NewDbContext();
            var invoiceId = await db.Invoice.Where(i => i.DeletedOn == null).Select(i => i.Id).FirstAsync();
            using var s = await WebSession.StaffAsync(app, "admin");
            var html = WebUtility.HtmlDecode(await s.HtmlAsync($"/billing/invoice?id={invoiceId}"));   // Razor encodes Urdu as entities
            Assert.Contains($"<div class=\"ms-invoice__clinicname\">{Full}</div>", html);
            Assert.Contains("ایڈوانسڈ انسٹی ٹیوٹ آف میڈیکل سائنسز", html);
            Assert.Contains($"Computer-generated invoice · {Short} ·", html);
        }

        [Fact]
        public async Task Notifications_name_the_institute()
        {
            await using var db = app.NewDbContext();
            Assert.True(await db.Notification.AnyAsync(n => n.Body != null && n.Body.Contains(Short + ", Room")),
                "Expected seeded reminders like “… · AIMS, Room 4”");
        }

        [Fact]
        public async Task No_page_still_shows_the_old_names()
        {
            var pages = new[] { "/account/login", "/docs", "/docs/api", "/docs/guides/appointment-lifecycle", "/portal/login" };
            using var anon = new WebSession(app);
            foreach (var p in pages) AssertNoOldName(p, await anon.HtmlAsync(p));
            using var staff = await WebSession.StaffAsync(app, "admin");
            foreach (var p in new[] { "/dashboard/index", "/admin/index", "/billing/index", "/notification/index" })
                AssertNoOldName(p, await staff.HtmlAsync(p));
        }

        private static void AssertNoOldName(string page, string html)
        {
            // "MediSlot" may remain only in code identifiers (window.MediSlot in scripts), never as visible text.
            var visible = System.Text.RegularExpressions.Regex.Replace(html, "<script[\\s\\S]*?</script>", "");
            Assert.False(visible.Contains("City Care"), $"{page} still says City Care");
            Assert.False(System.Text.RegularExpressions.Regex.IsMatch(visible, ">[^<]*MediSlot[^<]*<"), $"{page} still shows MediSlot");
        }
    }
}
