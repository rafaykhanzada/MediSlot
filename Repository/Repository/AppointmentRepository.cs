using Core.Data.DataContext;
using Core.Data.Entities;
using Repository.IRepository;

namespace Repository.Repository
{
    public class AppointmentRepository(ApplicationDbContext context) : RepositoryBase<Appointment>(context), IAppointmentRepository
    {
    }
}
