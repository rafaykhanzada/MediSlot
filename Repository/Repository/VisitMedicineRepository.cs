using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class VisitMedicineRepository(ApplicationDbContext context) : RepositoryBase<VisitMedicine>(context), IVisitMedicineRepository
    {
    }
}
