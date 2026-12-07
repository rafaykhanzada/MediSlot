using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class PaymentRepository(ApplicationDbContext context) : RepositoryBase<Payment>(context), IPaymentRepository
    {
    }
}
