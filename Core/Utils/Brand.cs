namespace Core.Utils
{
    /// <summary>
    /// The institution's names, from the "Clinic" configuration section, with the design's values as defaults.
    /// Short is the wordmark (logo, titles, messages); Name is the full name (sign-in, sidebar, invoice heading).
    /// </summary>
    public static class Brand
    {
        public static string Short => Get("ShortName", "AIMS");
        public static string Name => Get("Name", "Advanced Institute of Medical Sciences");
        public static string NameUrdu => Get("NameUrdu", "ایڈوانسڈ انسٹی ٹیوٹ آف میڈیکل سائنسز");
        public static string City => Get("City", "Karachi");

        private static string Get(string key, string fallback)
        {
            var value = Config.config?[$"Clinic:{key}"];
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }
    }
}
