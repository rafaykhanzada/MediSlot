namespace MediSlot.Docs
{
    public class DocsHomeVM
    {
        public string Query { get; set; } = string.Empty;
        public List<DocHit> Results { get; set; } = [];
        public DocsSupportVM Support { get; set; } = new();
        public bool HasQuery => DocsCatalog.Words(Query).Length > 0;
        public string ResultLine => $"{Results.Count} {(Results.Count == 1 ? "guide" : "guides")} for “{Query}”";
    }

    public class DocsGuideVM
    {
        public DocGuide Guide { get; set; } = default!;
        public DocGuide? Previous { get; set; }
        public DocGuide? Next { get; set; }
        public List<DocGuide> Related { get; set; } = [];
        public DocsSupportVM Support { get; set; } = new();
    }

    public class DocsSupportVM
    {
        public string? Email { get; set; }
        /// <summary>Where "Suggest an edit" / "Edit this page" go, e.g. the repository's docs folder.</summary>
        public string? EditUrl { get; set; }
        public bool Any => !string.IsNullOrWhiteSpace(Email) || !string.IsNullOrWhiteSpace(EditUrl);
    }
}
