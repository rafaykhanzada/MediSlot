using System.Text.RegularExpressions;

namespace MediSlot.Tests.Infrastructure
{
    /// <summary>A browser-like session: cookies kept, redirects not followed, anti-forgery tokens read from the page.</summary>
    public sealed partial class WebSession : IDisposable
    {
        public HttpClient Client { get; }

        public WebSession(MediSlotApp app) => Client = app.NewClient();

        /// <summary>Signs in on /account/login (staff). Asserts it worked.</summary>
        public static async Task<WebSession> StaffAsync(MediSlotApp app, string user, string password = MediSlotApp.Password)
        {
            var s = new WebSession(app);
            var res = await s.LoginAsync(user, password);
            Assert.True(res.StatusCode == HttpStatusCode.Redirect, $"Sign-in as {user} returned {(int)res.StatusCode}");
            return s;
        }

        /// <summary>Signs in on /portal/login with CNIC or mobile. Asserts it worked.</summary>
        public static async Task<WebSession> PatientAsync(MediSlotApp app, string login, string password = MediSlotApp.Password)
        {
            var s = new WebSession(app);
            var res = await s.PortalLoginAsync(login, password);
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Equal("/portal/home", res.Headers.Location?.OriginalString);
            return s;
        }

        public Task<HttpResponseMessage> LoginAsync(string user, string password) =>
            PostAsync("/account/login", "/account/login", ("UserName", user), ("Password", password));

        public Task<HttpResponseMessage> PortalLoginAsync(string login, string password) =>
            PostAsync("/portal/login", "/portal/login", ("Login", login), ("Password", password));

        public Task<HttpResponseMessage> GetAsync(string url) => Client.GetAsync(url);

        /// <summary>GETs a page that must answer 200 and returns its HTML.</summary>
        public async Task<string> HtmlAsync(string url)
        {
            var res = await Client.GetAsync(url);
            var body = await res.Content.ReadAsStringAsync();
            Assert.True(res.StatusCode == HttpStatusCode.OK,
                $"GET {url} returned {(int)res.StatusCode} {res.Headers.Location}{Environment.NewLine}{Excerpt(body)}");
            return body;
        }

        public async Task<string> TokenAsync(string pageUrl)
        {
            var html = await HtmlAsync(pageUrl);
            var m = TokenRegex().Match(html);
            Assert.True(m.Success, $"No anti-forgery token on {pageUrl}");
            return WebUtility.HtmlDecode(m.Groups[1].Value);
        }

        /// <summary>Posts a form, with the anti-forgery token taken from <paramref name="tokenPage"/>. Repeat a key for list values.</summary>
        public async Task<HttpResponseMessage> PostAsync(string url, string tokenPage, params (string Key, string? Value)[] fields)
        {
            var token = await TokenAsync(tokenPage);
            var form = fields.Where(f => f.Value != null).Select(f => new KeyValuePair<string, string>(f.Key, f.Value!)).ToList();
            form.Add(new("__RequestVerificationToken", token));
            return await Client.PostAsync(url, new FormUrlEncodedContent(form));
        }

        public static string Excerpt(string body) => body.Length > 600 ? body[..600] + "…" : body;

        [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
        private static partial Regex TokenRegex();

        public void Dispose() => Client.Dispose();
    }

    public static class ResponseAssert
    {
        /// <summary>Asserts a redirect whose target starts with <paramref name="prefix"/> (case-insensitive).</summary>
        public static string Redirects(HttpResponseMessage res, string prefix)
        {
            var location = res.Headers.Location?.OriginalString ?? "";
            Assert.True(res.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found,
                $"Expected a redirect to {prefix}, got {(int)res.StatusCode}");
            var path = location.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? new Uri(location).PathAndQuery : location;
            Assert.True(path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase), $"Expected a redirect to {prefix}, got {location}");
            return path;
        }

        public static void AccessDenied(HttpResponseMessage res) => Redirects(res, "/Account/AccessDenied");

        /// <summary>The login page is the default route, so RedirectToAction("Login") produces "/".</summary>
        public static void ToLoginPage(HttpResponseMessage res)
        {
            var path = Redirects(res, "/");
            Assert.True(path == "/" || path.StartsWith("/account/login", StringComparison.OrdinalIgnoreCase), $"Expected the login page, got {path}");
        }

        public static void SignInRequired(HttpResponseMessage res) => Redirects(res, "/Account/Login");
    }
}
