using Core.Constants;
using Core.Data.Entities;
using Core.Domain.People;
using Core.Domain.ValueObjects;

namespace Core.Domain.Factories
{
    /// <summary>The kinds of sign-in account the clinic creates.</summary>
    public enum AccountKind { Admin, Receptionist, Doctor, Patient }

    /// <summary>
    /// FACTORY PATTERN — the one place user accounts (Identity <see cref="User"/> rows) and staff members are created.
    /// Staff invites, patient-portal invites, the admin seed and the demo seed all call <see cref="CreateAccount"/>;
    /// the appointment lifecycle gets the acting staff member from <see cref="CreateStaffMember"/>.
    /// Each kind gets its own defaults: doctors are titled "Dr.", only receptionists have a desk, patients get a
    /// placeholder e-mail (they sign in with CNIC or mobile), and phone numbers are normalised.
    /// </summary>
    public static class UserFactory
    {
        /// <summary>Identity needs a unique e-mail; portal patients don't have one, so a non-deliverable address is used.</summary>
        public const string PatientEmailDomain = "portal.medislot.invalid";

        public static User CreateAccount(AccountKind kind, string userName, string name, string? email = null, string? phone = null,
            string? desk = null, bool emailConfirmed = false, string? createdBy = null, DateTime? createdOn = null)
        {
            if (string.IsNullOrWhiteSpace(userName)) throw new ArgumentException("A user name is required.", nameof(userName));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A name is required.", nameof(name));

            name = name.Trim();
            if (kind == AccountKind.Doctor && !name.StartsWith("Dr.", StringComparison.OrdinalIgnoreCase)) name = "Dr. " + name;
            if (kind == AccountKind.Patient && string.IsNullOrWhiteSpace(email)) email = $"{userName}@{PatientEmailDomain}";

            return new User
            {
                UserName = userName,
                Email = email,
                EmailConfirmed = emailConfirmed,
                Name = name,
                PhoneNumber = string.IsNullOrWhiteSpace(phone) ? null : PhoneNumber.TryParse(phone, out var p) ? p!.ToString() : phone.Trim(),
                Desk = kind == AccountKind.Receptionist && !string.IsNullOrWhiteSpace(desk) ? desk.Trim() : null,
                CreatedOn = createdOn ?? DateTime.Now,
                CreatedBy = createdBy,
                IsActive = true
            };
        }

        /// <summary>The Identity role for an account kind.</summary>
        public static string RoleFor(AccountKind kind) => kind switch
        {
            AccountKind.Admin => ApplicationRole.Admin,
            AccountKind.Receptionist => ApplicationRole.Receptionist,
            AccountKind.Doctor => ApplicationRole.Doctor,
            _ => ApplicationRole.Patient
        };

        /// <summary>
        /// The front-desk staff member behind a signed-in account: an <see cref="Administrator"/> for admins,
        /// otherwise a <see cref="Receptionist"/>. (Doctors and patients are their own entities.)
        /// </summary>
        public static Staff CreateStaffMember(User user, IEnumerable<string> roles)
        {
            ArgumentNullException.ThrowIfNull(user);
            var name = user.Name ?? user.UserName ?? "Staff";
            var list = roles as ICollection<string> ?? roles.ToList();
            if (list.Contains(ApplicationRole.Receptionist) && !list.Contains(ApplicationRole.Admin))
                return new Receptionist(name, user.Desk);
            if (list.Contains(ApplicationRole.Admin)) return new Administrator(name);
            return new Receptionist(name, user.Desk);
        }
    }
}
