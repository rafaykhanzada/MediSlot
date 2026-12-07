namespace Service.IServices
{
    /// <summary>Development-only sample data (patients, doctors, schedules, appointments, invoices…).</summary>
    public interface IDemoDataSeeder
    {
        Task SeedAsync();
    }
}
