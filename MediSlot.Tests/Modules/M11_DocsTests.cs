using System.Text.Json;
using System.Text.RegularExpressions;
using MediSlot.Docs;

namespace MediSlot.Tests.Modules
{
    /// <summary>Documentation: public pages, search, every guide, links and anchors, feedback.</summary>
    [Collection(AppCollection.Name)]
    public partial class M11_DocsTests(MediSlotApp app)
    {
        private static IEnumerable<string> AllPages() =>
            new[] { DocsCatalog.HomeUrl, DocsCatalog.ApiUrl }.Concat(DocsCatalog.Guides.Select(g => g.Url));

        public static TheoryData<string> Pages()
        {
            var data = new TheoryData<string>();
            foreach (var p in AllPages()) data.Add(p);
            return data;
        }

        [Theory]
        [MemberData(nameof(Pages))]
        public async Task Page_opens_without_signing_in(string url)
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync(url);
            Assert.Contains(">AIMS<", html);                    // the institute's wordmark
            Assert.Contains("msd-top", html);                  // docs header, not the staff shell
            Assert.DoesNotContain("ms-side__foot", html);       // no staff sidebar
            Assert.DoesNotMatch(InlineStyle(), html);           // views use classes only
        }

        [Fact]
        public async Task Every_guide_shows_its_title_sections_and_neighbours()
        {
            using var s = new WebSession(app);
            for (var i = 0; i < DocsCatalog.Guides.Count; i++)
            {
                var g = DocsCatalog.Guides[i];
                var html = WebUtility.HtmlDecode(await s.HtmlAsync(g.Url));
                Assert.Contains($"<h1 class=\"msd-article__title\">{g.Title}</h1>", html);
                Assert.Contains("On this page", html);
                Assert.Matches($"href=\"{Regex.Escape(g.Url)}\" aria-current=\"page\"", html);
                var next = i + 1 < DocsCatalog.Guides.Count ? DocsCatalog.Guides[i + 1].Url : DocsCatalog.ApiUrl;
                Assert.Contains($"msd-prevnext__link--next\" href=\"{next}\"", html);
            }
        }

        [Fact]
        public async Task Unknown_guide_is_404()
        {
            using var s = new WebSession(app);
            var res = await s.GetAsync("/docs/guides/no-such-guide");
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        }

        [Fact]
        public async Task Signed_in_staff_and_patients_can_read_the_docs_too()
        {
            using (var staff = await WebSession.StaffAsync(app, "rabia.saleem"))
                await staff.HtmlAsync(DocsCatalog.GuideUrl("appointment-lifecycle"));
            using var patient = await WebSession.PatientAsync(app, "35202-1234567-1");
            await patient.HtmlAsync(DocsCatalog.GuideUrl("patient-portal"));
        }

        [Theory]
        [InlineData("check in", "Appointment lifecycle")]
        [InlineData("close hours", "Open or close a doctor&#x27;s hours")]
        [InlineData("invoice", "Print a visit bill and A4 invoice")]
        [InlineData("webhook", "Webhooks and events")]
        [InlineData("CNIC", "Register a patient with CNIC and MR number")]
        public async Task Search_without_javascript_lists_matching_guides(string q, string expected)
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync($"/docs?q={Uri.EscapeDataString(q)}");
            Assert.Contains($"for “{q}”", WebUtility.HtmlDecode(html));
            Assert.Contains($"<span class=\"msd-result__title\">{expected}</span>", html);
            Assert.Contains("data-docs-none hidden=\"hidden\"", html);
        }

        [Fact]
        public async Task Search_with_no_match_says_so()
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync("/docs?q=zzqx");
            Assert.Contains("0 guides for", WebUtility.HtmlDecode(html));
            Assert.Contains("data-docs-none>", html);
        }

        [Fact]
        public void Search_needs_every_word()
        {
            Assert.NotEmpty(DocsCatalog.Search("book slot"));
            Assert.Empty(DocsCatalog.Search("book zzqx"));
            Assert.Empty(DocsCatalog.Search("   "));
            Assert.All(DocsCatalog.Chips, c => Assert.NotEmpty(DocsCatalog.Search(c.Query)));
        }

        [Fact]
        public async Task Live_search_index_lists_every_guide()
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync(DocsCatalog.HomeUrl);
            var json = SearchIndex().Match(html);
            Assert.True(json.Success, "No search index on the home page");
            var hrefs = JsonDocument.Parse(json.Groups[1].Value).RootElement.EnumerateArray()
                .Select(e => e.GetProperty("href").GetString()).ToHashSet();
            Assert.All(DocsCatalog.Guides, g => Assert.Contains(g.Url, hrefs));
            Assert.Contains(DocsCatalog.ApiUrl, hrefs);
        }

        [Fact]
        public async Task Every_docs_link_and_anchor_resolves()
        {
            using var s = new WebSession(app);
            var pages = new Dictionary<string, string>();
            async Task<string> Page(string path) => pages.TryGetValue(path, out var h) ? h : pages[path] = await s.HtmlAsync(path);

            var broken = new List<string>();
            foreach (var from in AllPages())
            {
                foreach (Match m in Href().Matches(await Page(from)))
                {
                    var href = WebUtility.HtmlDecode(m.Groups[1].Value);
                    if (href.StartsWith("mailto:") || href.StartsWith("http")) continue;
                    var hashAt = href.IndexOf('#');
                    var path = hashAt >= 0 ? href[..hashAt] : href;
                    var anchor = hashAt >= 0 ? href[(hashAt + 1)..] : null;
                    if (path.Length == 0) path = from;
                    if (path.Contains('?')) path = path[..path.IndexOf('?')];
                    if (path == "/") continue;                      // "Open MediSlot": the app's sign-in page
                    if (!path.StartsWith("/docs")) { broken.Add($"{from}: unexpected link {href}"); continue; }
                    var target = await Page(path);
                    if (!string.IsNullOrEmpty(anchor) && !target.Contains($"id=\"{anchor}\""))
                        broken.Add($"{from}: {href} has no #{anchor}");
                }
            }
            Assert.True(broken.Count == 0, string.Join(Environment.NewLine, broken.Distinct()));
        }

        [Fact]
        public async Task Every_icon_the_docs_use_is_in_the_sprite()
        {
            using var s = new WebSession(app);
            var sprite = await s.HtmlAsync("/assets/images/icons.svg");
            var missing = new HashSet<string>();
            foreach (var page in AllPages())
                foreach (Match m in IconRef().Matches(await s.HtmlAsync(page)))
                    if (!sprite.Contains($"id=\"i-{m.Groups[1].Value}\"")) missing.Add($"{page}: i-{m.Groups[1].Value}");
            Assert.Empty(missing);
        }

        [Fact]
        public async Task Docs_assets_are_served()
        {
            using var s = new WebSession(app);
            foreach (var url in new[] { "/assets/css/docs.css", "/assets/js/docs.js" })
                Assert.Equal(HttpStatusCode.OK, (await s.GetAsync(url)).StatusCode);
        }

        [Fact]
        public async Task Lifecycle_guide_describes_the_real_rules()
        {
            using var s = new WebSession(app);
            var html = WebUtility.HtmlDecode(await s.HtmlAsync(DocsCatalog.GuideUrl("appointment-lifecycle")));
            Assert.Contains("Cannot complete a Cancelled appointment", html);
            Assert.Contains("15-minute grace period", html);
            Assert.Contains("Transition blocked", html);
            Assert.DoesNotContain("SMS sent", html);
            Assert.DoesNotContain("set in Admin", html);
            foreach (var id in new[] { "statuses", "transitions", "check-in", "reminders" })
                Assert.Contains($"href=\"#{id}\"", html);   // listed under "On this page"
        }

        [Fact]
        public async Task Support_buttons_are_hidden_until_configured()
        {
            using var s = new WebSession(app);
            var html = await s.HtmlAsync(DocsCatalog.HomeUrl);
            Assert.DoesNotContain("Contact support", html);
            Assert.DoesNotContain("Suggest an edit", html);
            Assert.Contains("Ask your AIMS administrator", html);
        }

        [Fact]
        public async Task Feedback_is_thanked_and_needs_a_token()
        {
            var url = DocsCatalog.GuideUrl("book-an-appointment");
            using var s = new WebSession(app);

            var res = await s.PostAsync("/docs/feedback", url, ("slug", "book-an-appointment"), ("helpful", "false"));
            Assert.StartsWith(url + "#feedback", ResponseAssert.Redirects(res, url));
            var after = WebUtility.HtmlDecode(await s.HtmlAsync(url));
            Assert.Contains("we’ll improve this page", after);
            Assert.DoesNotContain("data-docs-feedback", after);

            var token = await s.TokenAsync(url);
            var xhr = new HttpRequestMessage(HttpMethod.Post, "/docs/feedback")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    { ["slug"] = "book-an-appointment", ["helpful"] = "true", ["__RequestVerificationToken"] = token })
            };
            xhr.Headers.Add("X-Requested-With", "XMLHttpRequest");
            Assert.Equal(HttpStatusCode.NoContent, (await s.Client.SendAsync(xhr)).StatusCode);

            var unknown = await s.PostAsync("/docs/feedback", url, ("slug", "nope"), ("helpful", "true"));
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

            var noToken = await s.Client.PostAsync("/docs/feedback", new FormUrlEncodedContent(new Dictionary<string, string>
                { ["slug"] = "book-an-appointment", ["helpful"] = "true" }));
            Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        }

        [GeneratedRegex("\\sstyle=\"")]
        private static partial Regex InlineStyle();

        [GeneratedRegex("<script type=\"application/json\" data-docs-index>(.*?)</script>", RegexOptions.Singleline)]
        private static partial Regex SearchIndex();

        [GeneratedRegex("<a[^>]*\\shref=\"([^\"]+)\"")]
        private static partial Regex Href();

        [GeneratedRegex("#i-([a-z0-9-]+)\"")]
        private static partial Regex IconRef();
    }
}
