using Microsoft.AspNetCore.WebUtilities;

namespace MediSlot.Models
{
    /// <summary>Model for the design's pagination bar (Shared/_Pager).</summary>
    public sealed class PagerVM
    {
        public int Page { get; init; }
        public int TotalPages { get; init; }
        public int PageSize { get; init; }
        public string Path { get; init; } = string.Empty;
        /// <summary>Current query string values; "page" is replaced per link.</summary>
        public Dictionary<string, string?> Query { get; init; } = [];

        public string Url(int page)
        {
            var q = Query.Where(kv => !string.IsNullOrEmpty(kv.Value) && kv.Key != "page")
                         .ToDictionary(kv => kv.Key, kv => kv.Value);
            if (page > 1) q["page"] = page.ToString();
            return QueryHelpers.AddQueryString(Path, q);
        }

        /// <summary>Page numbers to show: 1 2 3 … last, with gaps as null.</summary>
        public IEnumerable<int?> Slots()
        {
            if (TotalPages <= 7)
            {
                for (var i = 1; i <= TotalPages; i++) yield return i;
                yield break;
            }
            var set = new SortedSet<int> { 1, TotalPages, Page - 1, Page, Page + 1 };
            if (Page <= 3) { set.Add(2); set.Add(3); }
            if (Page >= TotalPages - 2) { set.Add(TotalPages - 1); set.Add(TotalPages - 2); }
            int? prev = null;
            foreach (var p in set.Where(p => p >= 1 && p <= TotalPages))
            {
                if (prev != null && p - prev > 1) yield return null;
                yield return p;
                prev = p;
            }
        }
    }
}
