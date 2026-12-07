using System.Security.Claims;
using Core.Constants;
using Core.Data.Entities;

namespace MediSlot.Models
{
    /// <summary>
    /// What the app shell (sidebar + top bar) shows about the signed-in user.
    /// Built once per request in _Layout and passed to _Sidebar / _Topbar.
    /// </summary>
    public sealed class ShellUser
    {
        public string DisplayName { get; init; } = string.Empty;
        public string FirstName { get; init; } = string.Empty;
        public string Initials { get; init; } = string.Empty;

        /// <summary>Role name as stored in Identity (Admin, Receptionist, Doctor, Patient, User, Guest).</summary>
        public string Role { get; init; } = string.Empty;

        /// <summary>Line under the user's name: "Administrator", "Receptionist" or the doctor's specialization.</summary>
        public string RoleLabel { get; set; } = string.Empty;

        /// <summary>Sidebar section caption: "Administration", "Reception" or "Doctor".</summary>
        public string NavCaption { get; init; } = string.Empty;

        /// <summary>Sprite icon for the role (shield = admin, clipboard = reception, doctor, user = patient).</summary>
        public string RoleIcon { get; init; } = string.Empty;

        /// <summary>Avatar colour modifier from the design (violet = admin, teal = reception, blue = doctor).</summary>
        public string AvatarClass { get; init; } = string.Empty;

        /// <summary>Unread notifications for the top-bar badge and the sidebar count.</summary>
        public int Unread { get; set; }

        /// <summary>Patients waiting in the doctor's queue (sidebar count on "Today's queue").</summary>
        public int QueueCount { get; set; }

        public bool IsAdmin => Role == ApplicationRole.Admin;
        public bool IsDoctor => Role == ApplicationRole.Doctor;
        public bool IsPatient => Role == ApplicationRole.Patient;
        public bool IsReceptionist => !IsAdmin && !IsDoctor && !IsPatient;

        /// <summary>The role's own label (menu "Current" item).</summary>
        public string RoleName => Role switch
        {
            ApplicationRole.Admin => "Administrator",
            ApplicationRole.Doctor => "Doctor",
            ApplicationRole.Patient => "Patient",
            _ => "Receptionist"
        };

        public static ShellUser From(ClaimsPrincipal principal, User? user)
        {
            var roles = principal.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
            // A user with several roles gets the most privileged shell.
            var role = new[] { ApplicationRole.Admin, ApplicationRole.Receptionist, ApplicationRole.Doctor, ApplicationRole.Patient }
                           .FirstOrDefault(roles.Contains)
                       ?? roles.FirstOrDefault()
                       ?? ApplicationRole.RegisterUser;

            var name = !string.IsNullOrWhiteSpace(user?.Name) ? user!.Name!.Trim()
                     : principal.Identity?.Name ?? string.Empty;

            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                            .Where(p => !p.EndsWith('.'))   // skip "Dr."
                            .ToArray();
            var initials = parts.Length switch
            {
                0 => "?",
                1 => parts[0][..Math.Min(2, parts[0].Length)],
                _ => $"{parts[0][0]}{parts[^1][0]}"
            };

            return new ShellUser
            {
                DisplayName = name,
                FirstName = parts.Length > 0 ? parts[0] : name,
                Initials = initials.ToUpperInvariant(),
                Role = role,
                RoleLabel = role switch
                {
                    ApplicationRole.Admin => "Administrator",
                    ApplicationRole.Doctor => "Doctor",
                    ApplicationRole.Patient => "Patient",
                    _ => "Receptionist"
                },
                NavCaption = role switch
                {
                    ApplicationRole.Admin => "Administration",
                    ApplicationRole.Doctor => "Doctor",
                    _ => "Reception"
                },
                RoleIcon = role switch
                {
                    ApplicationRole.Admin => "shield",
                    ApplicationRole.Doctor => "doctor",
                    ApplicationRole.Patient => "user",
                    _ => "clipboard"
                },
                AvatarClass = role switch
                {
                    ApplicationRole.Admin => "ms-avatar--violet",
                    ApplicationRole.Doctor => "ms-avatar--blue",
                    _ => "ms-avatar--teal"
                }
            };
        }
    }
}
