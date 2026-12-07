using Core.Data.DataContext;
using Repository.IRepository;
using Repository.Repository;

namespace UnitofWork
{
    public class UnitOfWork(ApplicationDbContext _db) : IUnitOfWork, IDisposable
    {
        public IRepositoryBase<object> _repositoryBase;
        private IPatientRepository? _patientRepository;
        private IDoctorRepository? _doctorRepository;
        private ISpecializationRepository? _specializationRepository;
        // private I{Entity}Repository _{entity}Repository;

        public IRepositoryBase<object> RepositoryBase => _repositoryBase ??= new RepositoryBase<object>(_db);
        public IPatientRepository PatientRepository => _patientRepository ??= new PatientRepository(_db);
        public IDoctorRepository DoctorRepository => _doctorRepository ??= new DoctorRepository(_db);
        public ISpecializationRepository SpecializationRepository => _specializationRepository ??= new SpecializationRepository(_db);
        // public I{Entity}Repository {Entity}Repository => _{entity}Repository ??= new {Entity}Repository(_db);

        public async Task<int> CompleteAsync() => await _db.SaveChangesAsync();
        public int Complete() => _db.SaveChanges();
        /// <summary>Begins a database transaction on the shared context (used by booking's clash check).</summary>
        public Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginTransactionAsync(System.Data.IsolationLevel level = System.Data.IsolationLevel.Serializable)
            => Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.BeginTransactionAsync(_db.Database, level);
        public void Rollback()
        {
            _db.ChangeTracker.Entries().ToList().ForEach(x => x.Reload());
        }
        // ⚠️ G18: disposes the DI-owned DbContext.
        public void Dispose()
        {
            _db.Dispose();
        }
    }
}
