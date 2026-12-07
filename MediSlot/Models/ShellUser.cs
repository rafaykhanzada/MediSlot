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

        /// <summary>Role name as stored in Identity (Admin, User, Guest).</summary>
        public string Role { get; init; } = string.Empty;

        /// <summary>Role as shown under the user's name (e.g. "Administrator").</summary>
        public string RoleLabel { get; init; } = string.Empty;

        /// <summary>Sidebar section caption: "Administration" or "Reception".</summary>
        public string NavCaption { get; init; } = string.Empty;

        /// <summary>Sprite icon for the role (shield = admin, clipboard = reception).</summary>
        public string RoleIcon { get; init; } = string.Empty;

        /// <summary>Avatar colour modifier from the design (violet = admin, teal = reception).</summary>
        public string AvatarClass { get; init; } = string.Empty;

        public bool IsAdmin { get; init; }

        public static ShellUser From(ClaimsPrincipal principal, User? user)
        {
            var role = principal.FindFirstValue(ClaimTypes.Role) ?? ApplicationRole.RegisterUser;
            var isAdmin = role == ApplicationRole.Admin;
            var name = !string.IsNullOrWhiteSpace(user?.Name) ? user!.Name!.Trim()
                     : principal.Identity?.Name ?? string.Empty;

            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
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
                RoleLabel = isAdmin ? "Administrator" : role,
                NavCaption = isAdmin ? "Administration" : "Reception",
                RoleIcon = isAdmin ? "shield" : "clipboard",
                AvatarClass = isAdmin ? "ms-avatar--violet" : "ms-avatar--teal",
                IsAdmin = isAdmin
            };
        }
    }
}
