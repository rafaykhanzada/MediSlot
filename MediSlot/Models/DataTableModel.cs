namespace MediSlot.Models
{
    public class DataTableModel
    {
        public int PageSize { get; set; }
        public string Draw { get; set; }
        public int PageIndex { get; internal set; }
    }
}
