using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class SpecializationRepository(ApplicationDbContext context) : RepositoryBase<Specialization>(context), ISpecializationRepository
    {
    }
}
