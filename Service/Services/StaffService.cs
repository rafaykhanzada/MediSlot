using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Service.IServices;
using UnitofWork;

namespace Service.Services
{
    /// <summary>
    /// Staff accounts are the existing Identity users (tblUser) in the Admin, Receptionist or Doctor role.
    /// Doctors also have a <see cref="Doctor"/> profile linked by UserId.
    /// </summary>
    public class StaffService(UserManager<User> userManager, IUnitOfWork unitOfWork, ILogger<StaffService> logger) : IStaffService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly UserManager<User> _userManager = userManager;
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<StaffService> _logger = logger;

        private static readonly (string Key, string Role)[] RoleMap =
        [
            ("admin", ApplicationRole.Admin),
            ("receptionist", ApplicationRole.Receptionist),
            ("doctor", ApplicationRole.Doctor)
        ];

        private static string RoleName(string key) => RoleMap.First(r => r.Key == key).Role;

        /// <summary>user id → role key, most privileged role first (admin › receptionist › doctor).</summary>
        private async Task<Dictionary<string, (User User, string Role)>> StaffUsersAsync()
        {
            var map = new Dictionary<string, (User, string)>();
            foreach (var (key, role) in RoleMap)
            {
                foreach (var u in await _userManager.GetUsersInRoleAsync(role))
                {
                    if (u.DeletedOn == null && !map.ContainsKey(u.Id)) map[u.Id] = (u, key);
                }
            }
            return map;
        }

        public async Task<ResultModel> List(string? tab)
        {
            try
            {
                var users = await StaffUsersAsync();
                var ids = users.Keys.ToList();
                var doctors = await _unitOfWork.DoctorRepository.Query()
                    .Where(d => d.DeletedOn == null && d.UserId != null && ids.Contains(d.UserId))
                    .Select(d => new
                    {
                        d.Id,
                        d.UserId,
                        d.IsOnLeave,
                        Spec = d.Specializations.OrderByDescending(s => s.IsPrimary).ThenBy(s => s.Specialization!.Name)
                                                .Select(s => s.Specialization!.Name).FirstOrDefault()
                    })
                    .ToListAsync();
                var byUser = doctors.ToDictionary(d => d.UserId!);

                var rows = users.Values.Select(x =>
                {
                    var (u, role) = x;
                    byUser.TryGetValue(u.Id, out var doc);
                    var invited = u.PasswordHash == null;
                    var (status, key) = !u.IsActive ? ("Inactive", "inactive")
                        : invited ? ("Invited", "invited")
                        : doc?.IsOnLeave == true ? ("On leave", "leave")
                        : ("Active", "active");
                    return new StaffRowVM
                    {
                        Id = u.Id,
                        Name = u.Name ?? u.UserName ?? string.Empty,
                        Email = u.Email,
                        UserName = u.UserName,
                        Role = role,
                        Area = role switch
                        {
                            "doctor" => doc?.Spec ?? "No profile yet",
                            "receptionist" => u.Desk ?? "Front desk",
                            _ => u.Desk ?? "Clinic administration"
                        },
                        Status = status,
                        StatusKey = key,
                        Avatar = doc != null ? Fmt.Avatar(doc.Id) : Fmt.Avatar((u.Name ?? u.Id).Sum(c => c)),
                        DoctorId = doc?.Id,
                        IsSelf = u.Id == UserId,
                        IsActive = u.IsActive,
                        IsInvited = invited
                    };
                }).ToList();

                var current = tab is "doctor" or "receptionist" or "admin" ? tab : "all";
                var order = new Dictionary<string, int> { ["doctor"] = 0, ["receptionist"] = 1, ["admin"] = 2 };
                var page = new StaffPageVM
                {
                    Tab = current,
                    Counts = new Dictionary<string, int>
                    {
                        ["all"] = rows.Count,
                        ["doctor"] = rows.Count(r => r.Role == "doctor"),
                        ["receptionist"] = rows.Count(r => r.Role == "receptionist"),
                        ["admin"] = rows.Count(r => r.Role == "admin")
                    },
                    Rows = rows.Where(r => current == "all" || r.Role == current)
                               .OrderByDescending(r => r.IsInvited && r.IsActive)
                               .ThenBy(r => order[r.Role])
                               .ThenBy(r => r.Name.Replace("Dr. ", string.Empty))
                               .ToList()
                };
                _resultModel.Data = page;
                _resultModel.Success = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> Get(string id)
        {
            var users = await StaffUsersAsync();
            if (!users.TryGetValue(id, out var x))
            {
                _resultModel.Message = MessageString.NotFound;
                return _resultModel;
            }
            if (x.Role == "doctor")
            {
                var doctorId = await _unitOfWork.DoctorRepository.Query()
                    .Where(d => d.UserId == id && d.DeletedOn == null).Select(d => (int?)d.Id).FirstOrDefaultAsync();
                _resultModel.Success = doctorId != null;
                if (doctorId is int did) _resultModel.Data = did;
                if (doctorId == null) _resultModel.Message = "This doctor has no profile yet.";
                return _resultModel;
            }
            _resultModel.Data = new StaffFormVM
            {
                Id = x.User.Id,
                Role = x.Role,
                FullName = x.User.Name ?? string.Empty,
                Email = x.User.Email ?? string.Empty,
                Phone = x.User.PhoneNumber,
                Desk = x.User.Desk
            };
            _resultModel.Success = true;
            return _resultModel;
        }

        public async Task<ResultModel> Invite(StaffFormVM model)
        {
            User? user = null;
            try
            {
                var email = model.Email.Trim();
                if (await _userManager.FindByEmailAsync(email) != null)
                {
                    _resultModel.Message = $"{email} already has an account.";
                    return _resultModel;
                }

                int? specId = null;
                if (model.Role == "doctor")
                {
                    specId = await _unitOfWork.SpecializationRepository.Query()
                        .Where(s => s.Id == model.SpecializationId && s.DeletedOn == null).Select(s => (int?)s.Id).FirstOrDefaultAsync();
                    if (specId == null)
                    {
                        _resultModel.Message = "Choose a specialization for the doctor.";
                        return _resultModel;
                    }
                }

                var name = model.FullName.Trim();
                if (model.Role == "doctor" && !name.StartsWith("Dr.", StringComparison.OrdinalIgnoreCase)) name = "Dr. " + name;

                user = new User
                {
                    UserName = await FreeUserNameAsync(email),
                    Email = email,
                    EmailConfirmed = false,
                    Name = name,
                    PhoneNumber = string.IsNullOrWhiteSpace(model.Phone) ? null : Fmt.Phone(model.Phone),
                    Desk = model.Role == "receptionist" ? NullIfEmpty(model.Desk) : null,
                    CreatedOn = DateTime.Now,
                    CreatedBy = UserId,
                    IsActive = true
                };
                // No password: the person sets one from the invite link.
                var created = await _userManager.CreateAsync(user);
                if (!created.Succeeded)
                {
                    user = null;
                    _resultModel.Message = string.Join(" ", created.Errors.Select(e => e.Description));
                    return _resultModel;
                }
                await _userManager.AddToRoleAsync(user, RoleName(model.Role));

                if (model.Role == "doctor")
                {
                    var doctor = new Doctor
                    {
                        FullName = name,
                        Email = email,
                        Phone = user.PhoneNumber,
                        PmdcNumber = NullIfEmpty(model.PmdcNumber),
                        FeeOpd = model.FeeOpd,
                        FeeEmergency = model.FeeEmergency is > 0 ? model.FeeEmergency : null,
                        FeeFollowUp = model.FeeFollowUp,
                        SlotMinutes = 30,
                        UserId = user.Id,
                        CreatedOn = DateTime.Now,
                        CreatedBy = UserId,
                        IsActive = true
                    };
                    doctor.Specializations.Add(new DoctorSpecialization { SpecializationId = specId!.Value, IsPrimary = true });
                    _unitOfWork.DoctorRepository.Insert(doctor);
                    await _unitOfWork.CompleteAsync();
                }

                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                _resultModel.Data = new StaffInviteVM(user.Id, name, token);
                _resultModel.Success = true;
                _resultModel.Message = $"Invite created · {name} appears in the list as “Invited”.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
                // Don't leave a half-created account behind.
                if (user != null) await _userManager.DeleteAsync(user);
            }
            return _resultModel;
        }

        public async Task<ResultModel> Update(StaffFormVM model)
        {
            try
            {
                var users = await StaffUsersAsync();
                if (model.Id == null || !users.TryGetValue(model.Id, out var x) || x.Role == "doctor")
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                if (model.Role is not ("receptionist" or "admin"))
                {
                    _resultModel.Message = "Receptionists and admins can't be turned into doctors. Add the doctor as a new staff member.";
                    return _resultModel;
                }
                var user = x.User;
                var email = model.Email.Trim();
                var other = await _userManager.FindByEmailAsync(email);
                if (other != null && other.Id != user.Id)
                {
                    _resultModel.Message = $"{email} already has an account.";
                    return _resultModel;
                }

                if (x.Role == "admin" && model.Role != "admin")
                {
                    if (user.Id == UserId)
                    {
                        _resultModel.Message = "You can't remove your own admin role.";
                        return _resultModel;
                    }
                    if (await ActiveAdminCountAsync() <= 1 && user.IsActive)
                    {
                        _resultModel.Message = "The clinic needs at least one active admin.";
                        return _resultModel;
                    }
                }

                user.Name = model.FullName.Trim();
                user.Email = email;
                user.PhoneNumber = string.IsNullOrWhiteSpace(model.Phone) ? null : Fmt.Phone(model.Phone);
                user.Desk = model.Role == "receptionist" ? NullIfEmpty(model.Desk) : null;
                user.UpdatedOn = DateTime.Now;
                user.UpdatedBy = UserId;
                var updated = await _userManager.UpdateAsync(user);
                if (!updated.Succeeded)
                {
                    _resultModel.Message = string.Join(" ", updated.Errors.Select(e => e.Description));
                    return _resultModel;
                }

                if (model.Role != x.Role)
                {
                    await _userManager.RemoveFromRoleAsync(user, RoleName(x.Role));
                    await _userManager.AddToRoleAsync(user, RoleName(model.Role));
                    await _userManager.UpdateSecurityStampAsync(user);
                }

                _resultModel.Success = true;
                _resultModel.Message = $"{user.Name}'s details were updated.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> SetActive(string id, bool active)
        {
            try
            {
                var users = await StaffUsersAsync();
                if (!users.TryGetValue(id, out var x))
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                var user = x.User;
                if (!active)
                {
                    if (user.Id == UserId)
                    {
                        _resultModel.Message = "You can't deactivate your own account.";
                        return _resultModel;
                    }
                    if (x.Role == "admin" && user.IsActive && await ActiveAdminCountAsync() <= 1)
                    {
                        _resultModel.Message = "The clinic needs at least one active admin.";
                        return _resultModel;
                    }
                }

                user.IsActive = active;
                user.UpdatedOn = DateTime.Now;
                user.UpdatedBy = UserId;
                await _userManager.UpdateAsync(user);
                // Signs the person out of open sessions at the next security-stamp check.
                if (!active) await _userManager.UpdateSecurityStampAsync(user);

                if (x.Role == "doctor")
                {
                    var doctor = await _unitOfWork.DoctorRepository.Tracked().FirstOrDefaultAsync(d => d.UserId == user.Id && d.DeletedOn == null);
                    if (doctor != null)
                    {
                        doctor.IsActive = active;
                        doctor.UpdatedOn = DateTime.Now;
                        doctor.UpdatedBy = UserId;
                        await _unitOfWork.CompleteAsync();
                    }
                }

                _resultModel.Success = true;
                _resultModel.Message = active
                    ? $"{user.Name} can sign in again."
                    : $"{user.Name} was deactivated and can no longer sign in.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> RenewInvite(string id)
        {
            try
            {
                var users = await StaffUsersAsync();
                if (!users.TryGetValue(id, out var x))
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                if (x.User.PasswordHash != null)
                {
                    _resultModel.Message = $"{x.User.Name} has already set a password.";
                    return _resultModel;
                }
                var token = await _userManager.GeneratePasswordResetTokenAsync(x.User);
                _resultModel.Data = new StaffInviteVM(x.User.Id, x.User.Name ?? x.User.UserName ?? string.Empty, token);
                _resultModel.Success = true;
                _resultModel.Message = $"New invite link for {x.User.Name}.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task SyncDoctorAccount(int doctorId)
        {
            try
            {
                var doctor = await _unitOfWork.DoctorRepository.Query().FirstOrDefaultAsync(d => d.Id == doctorId);
                if (doctor?.UserId == null) return;
                var user = await _userManager.FindByIdAsync(doctor.UserId);
                if (user == null) return;

                user.Name = doctor.FullName;
                user.PhoneNumber = doctor.Phone;
                if (!string.IsNullOrWhiteSpace(doctor.Email))
                {
                    var other = await _userManager.FindByEmailAsync(doctor.Email);
                    if (other == null || other.Id == user.Id) user.Email = doctor.Email;
                }
                user.UpdatedOn = DateTime.Now;
                user.UpdatedBy = UserId;
                await _userManager.UpdateAsync(user);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
            }
        }

        private async Task<int> ActiveAdminCountAsync() =>
            (await _userManager.GetUsersInRoleAsync(ApplicationRole.Admin)).Count(u => u.IsActive && u.DeletedOn == null);

        /// <summary>User name from the email's local part ("owais.qureshi"), with a number added if taken.</summary>
        private async Task<string> FreeUserNameAsync(string email)
        {
            var allowed = "abcdefghijklmnopqrstuvwxyz0123456789-._";
            var stem = new string(email.Split('@')[0].ToLowerInvariant().Where(allowed.Contains).ToArray());
            if (stem.Length < 3) stem = "staff";
            var name = stem;
            for (var i = 2; await _userManager.FindByNameAsync(name) != null; i++) name = stem + i;
            return name;
        }

        private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
