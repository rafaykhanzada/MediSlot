using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class InvoiceItemRepository(ApplicationDbContext context) : RepositoryBase<InvoiceItem>(context), IInvoiceItemRepository
    {
    }
}
