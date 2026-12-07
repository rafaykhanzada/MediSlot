namespace Core.Paging
{
    /// <summary>
    /// In-memory paged list. PageIndex is zero-based.
    /// </summary>
    [Serializable]
    public class PagedList<T> : List<T>, IPagedList<T>
    {
        /// <summary>Pages an IQueryable (count + Skip/Take run in the database).</summary>
        public PagedList(IQueryable<T> source, int pageIndex, int pageSize)
        {
            Init(source.Count(), pageIndex, pageSize);
            AddRange(source.Skip(SkipCount).Take(PageSize).ToList());
        }

        /// <summary>Pages an already-materialised list.</summary>
        public PagedList(IList<T> source, int pageIndex, int pageSize)
        {
            Init(source.Count, pageIndex, pageSize);
            AddRange(source.Skip(SkipCount).Take(PageSize));
        }

        /// <summary>Wraps an already-paged slice whose total count is known.</summary>
        public PagedList(IEnumerable<T> pageItems, int pageIndex, int pageSize, int totalCount)
        {
            Init(totalCount, pageIndex, pageSize);
            AddRange(pageItems);
        }

        private void Init(int totalCount, int pageIndex, int pageSize)
        {
            PageSize = Math.Max(pageSize, 1);
            PageIndex = Math.Max(pageIndex, 0);
            TotalCount = totalCount;
            TotalPages = (int)Math.Ceiling(totalCount / (double)PageSize);
        }

        private int SkipCount => (int)Math.Min((long)PageIndex * PageSize, int.MaxValue);

        public int PageIndex { get; private set; }
        public int PageSize { get; private set; }
        public int TotalCount { get; private set; }
        public int TotalPages { get; private set; }

        public bool HasPreviousPage => PageIndex > 0;
        public bool HasNextPage => PageIndex + 1 < TotalPages;
    }
}
