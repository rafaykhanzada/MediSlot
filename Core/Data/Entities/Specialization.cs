using Core.Data.Common;
using System.ComponentModel.DataAnnotations;

namespace Core.Data.Entities
{
    /// <summary>A bookable specialization (Admin › Specializations; booking filters).</summary>
    public class Specialization : HasIdDate
    {
        [MaxLength(60)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(200)]
        public string? Description { get; set; }

        public ICollection<DoctorSpecialization> Doctors { get; set; } = [];
    }
}
