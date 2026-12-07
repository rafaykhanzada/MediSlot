using Core.Constants;
using Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Service.Services
{
    public partial class DemoDataSeeder
    {
        // ------------------------------------------------------------------ Patient portal (PortalMobile artboard)

        /// <summary>Design patients who use the portal. Logins use the DefaultPass secret; usernames are MR numbers.</summary>
        private static readonly string[] PortalPatients = ["MR-2026-00412", "MR-2025-01877", "MR-2026-00208"];

        /// <summary>
        /// Portal logins for a few design patients (Ahmed Raza first: the artboard's patient). Runs on existing
        /// databases too: only patients without a linked login get one.
        /// </summary>
        private async Task SeedPortalAccountsAsync()
        {
            var patients = await _db.Patient.Where(p => PortalPatients.Contains(p.MrNumber) && p.UserId == null && p.DeletedOn == null).ToListAsync();
            var count = 0;
            foreach (var p in patients)
            {
                var userName = p.MrNumber.ToLowerInvariant();
                var user = await EnsureUserAsync(userName, $"{userName}@portal.medislot.invalid", p.FullName, ApplicationRole.Patient);
                if (user == null) continue;
                user.EmailConfirmed = false;
                user.PhoneNumber = p.Phone;
                await _userManager.UpdateAsync(user);
                p.UserId = user.Id;
                count++;
            }
            if (count > 0)
            {
                await _db.SaveChangesAsync();
                _logger.LogInformation("Seeded {Count} patient portal logins.", count);
            }

            // Like staff accounts, a seeded patient starts with everything older than 90 minutes already read.
            var readBefore = DateTime.Now.AddMinutes(-90);
            var linked = await _db.Patient.Where(p => PortalPatients.Contains(p.MrNumber) && p.UserId != null)
                .Select(p => new { p.Id, UserId = p.UserId! }).ToListAsync();
            foreach (var p in linked)
            {
                if (await _db.NotificationRead.AnyAsync(r => r.UserId == p.UserId)) continue;
                var old = await _db.Notification.Where(n => n.PatientId == p.Id && n.Audience == NotificationAudience.Patient && n.At < readBefore)
                    .Select(n => n.Id).ToListAsync();
                _db.NotificationRead.AddRange(old.Select(id => new NotificationRead { NotificationId = id, UserId = p.UserId, ReadAt = DateTime.Now }));
            }
            await _db.SaveChangesAsync();
        }
    }
}
