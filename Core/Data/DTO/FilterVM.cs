namespace Core.Data.DTO
{
    public class FilterVM
    {
        public FilterVM()
        {
            SearchBy = "[]";
        }

        public DateTime? Start { get; set; }
        public DateTime? End { get; set; }
        public string? SearchBy { get; set; }
        public string? SortBy { get; set; }
        public string? SortDirection { get; set; }
    }
    public class SearchParams
    {
        public string? Key { get; set; }
        public string? Value   { get; set; }
        public string? Op   { get; set; }
    }
    public class DateFilterVM
    {
        public DateTime? Start { get; set; }
        public DateTime? End   { get; set; }
    }
}
