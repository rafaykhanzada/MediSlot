using Core.Data.Entities;

namespace Repository.IRepository
{
    public interface IPatientRepository : IRepositoryBase<Patient>
    {
        /// <summary>Next free MR number for the given year, e.g. MR-2026-00413.</summary>
        Task<string> NextMrNumberAsync(int year);
    }
}
