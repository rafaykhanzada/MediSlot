using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class ServiceItemRepository(ApplicationDbContext context) : RepositoryBase<ServiceItem>(context), IServiceItemRepository
    {
    }
}
