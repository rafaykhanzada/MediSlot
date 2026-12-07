using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class DoctorRepository(ApplicationDbContext context) : RepositoryBase<Doctor>(context), IDoctorRepository
    {
    }
}
