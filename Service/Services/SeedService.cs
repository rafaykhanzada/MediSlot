using Core.Constants;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Service.IServices;

namespace Service.Services
{
    public class SeedService(UserManager<User> userManager, RoleManager<Role> roleManager, ILogger<SeedService> logger) : ISeedService
    {
        private readonly ResultModel _resultModel = new();
        private readonly UserManager<User> _userManager = userManager;
        private readonly RoleManager<Role> _roleManager = roleManager;
        private readonly ILogger<SeedService> _logger = logger;

        public async Task<ResultModel> SeedAsync()
        {
            try
            {
                foreach (var roleName in ApplicationRole.All)
                {
                    if (await _roleManager.RoleExistsAsync(roleName))
                        continue;

                    await _roleManager.CreateAsync(new Role
                    {
                        Name = roleName,
                        CreatedOn = DateTime.Now,
                        IsActive = true
                    });
                }

                var existing = await _userManager.FindByNameAsync(DefaultString.AdminUserName);
                if (existing != null)
                {
                    // Development only: keep the admin's email and password in step with DefaultAdminEmail /
                    // DefaultPass, so changing the config takes effect on the next start without reseeding.
                    if (Config.env == "Development") await SyncDevAdminAsync(existing);
                    _resultModel.Success = true;
                    _resultModel.Message = MessageString.AlreadyExist;
                    return _resultModel;
                }

                var password = DefaultString.Password;
                if (string.IsNullOrWhiteSpace(password))
                {
                    _logger.LogWarning("DefaultPass is not configured — admin user not seeded. Set \"DefaultPass\" in MediSlot/appsettings.json");
                    _resultModel.Message = MessageString.ValidationError;
                    return _resultModel;
                }

                var admin = new User
                {
                    UserName = DefaultString.AdminUserName,
                    Email = DefaultString.AdminEmail,
                    EmailConfirmed = true,
                    Name = "Administrator",
                    CreatedOn = DateTime.Now,
                    IsActive = true
                };

                var created = await _userManager.CreateAsync(admin, password);
                if (!created.Succeeded)
                {
                    _logger.LogError("Admin seed failed: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
                    _resultModel.Message = MessageString.CreateError;
                    return _resultModel;
                }

                await _userManager.AddToRoleAsync(admin, ApplicationRole.Admin);
                _logger.LogInformation("Seeded admin user '{UserName}'.", admin.UserName);
                _resultModel.Success = true;
                _resultModel.Message = MessageString.Created;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Seeding failed — has the database been created? Run: dotnet ef database update --project Core --startup-project MediSlot");
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        private async Task SyncDevAdminAsync(User admin)
        {
            var email = DefaultString.AdminEmail;
            if (!string.Equals(admin.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                var r = await _userManager.SetEmailAsync(admin, email);
                if (r.Succeeded)
                {
                    admin.EmailConfirmed = true;
                    await _userManager.UpdateAsync(admin);
                    _logger.LogInformation("Development: admin email updated to {Email} from DefaultAdminEmail.", email);
                }
                else _logger.LogWarning("Development: could not update admin email: {Errors}", string.Join("; ", r.Errors.Select(e => e.Description)));
            }

            var password = DefaultString.Password;
            if (!string.IsNullOrWhiteSpace(password) && !await _userManager.CheckPasswordAsync(admin, password))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(admin);
                var r = await _userManager.ResetPasswordAsync(admin, token, password);
                if (r.Succeeded)
                {
                    await _userManager.ResetAccessFailedCountAsync(admin);
                    await _userManager.SetLockoutEndDateAsync(admin, null);
                    _logger.LogInformation("Development: admin password reset to DefaultPass.");
                }
                else _logger.LogWarning("Development: could not reset admin password: {Errors}", string.Join("; ", r.Errors.Select(e => e.Description)));
            }
        }
    }
}
