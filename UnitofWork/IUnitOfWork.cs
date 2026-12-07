using Repository.IRepository;

namespace UnitofWork
{
    public interface IUnitOfWork : IDisposable
    {
        Task<int> CompleteAsync();
        int Complete();
        void Rollback();
        // ⚠️ G8: RepositoryBase<object> wraps Set<object>() — object isn't an EF entity, so its methods fail at runtime. Don't use it.
        IRepositoryBase<object> RepositoryBase { get; }

        // G1: every new repository needs a property here + a lazy field in UnitOfWork.
        // I{Entity}Repository {Entity}Repository { get; }
    }
}
