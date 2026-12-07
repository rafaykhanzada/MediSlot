using Core.Data.DataContext;
using Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Repository.IRepository;

namespace Repository.Repository
{
    public class PatientRepository(ApplicationDbContext context) : RepositoryBase<Patient>(context), IPatientRepository
    {
        public async Task<string> NextMrNumberAsync(int year)
        {
            var prefix = $"MR-{year}-";
            var last = await _context.Patient.AsNoTracking()
                .Where(p => p.MrNumber.StartsWith(prefix))
                .OrderByDescending(p => p.MrNumber)
                .Select(p => p.MrNumber)
                .FirstOrDefaultAsync();
            var next = last != null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
            return $"{prefix}{next:00000}";
        }
    }
}
