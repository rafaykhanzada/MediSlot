using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class DoctorScheduleRepository(ApplicationDbContext context) : RepositoryBase<DoctorSchedule>(context), IDoctorScheduleRepository
    {
    }
}
