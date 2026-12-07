using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class VisitRecordRepository(ApplicationDbContext context) : RepositoryBase<VisitRecord>(context), IVisitRecordRepository
    {
    }
}
