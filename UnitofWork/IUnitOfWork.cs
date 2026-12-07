using Repository.IRepository;

namespace UnitofWork
{
    public interface IUnitOfWork : IDisposable
    {
        Task<int> CompleteAsync();
        int Complete();
        void Rollback();
        Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginTransactionAsync(System.Data.IsolationLevel level = System.Data.IsolationLevel.Serializable);
        // ⚠️ G8: RepositoryBase<object> wraps Set<object>() — object isn't an EF entity, so its methods fail at runtime. Don't use it.
        IRepositoryBase<object> RepositoryBase { get; }

        // G1: every new repository needs a property here + a lazy field in UnitOfWork.
        IPatientRepository PatientRepository { get; }
        IDoctorRepository DoctorRepository { get; }
        ISpecializationRepository SpecializationRepository { get; }
        // I{Entity}Repository {Entity}Repository { get; }
    }
}
