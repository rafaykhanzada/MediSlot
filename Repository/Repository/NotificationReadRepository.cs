using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class NotificationReadRepository(ApplicationDbContext context) : RepositoryBase<NotificationRead>(context), INotificationReadRepository
    {
    }
}
