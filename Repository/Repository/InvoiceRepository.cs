using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class InvoiceRepository(ApplicationDbContext context) : RepositoryBase<Invoice>(context), IInvoiceRepository
    {
    }
}
