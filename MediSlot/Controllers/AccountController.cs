using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MediSlot.Controllers
{
    public class AccountController(SignInManager<User> signInManager, UserManager<User> userManager, ILogger<AccountController> logger) : BaseController
    {
        private readonly SignInManager<User> _signInManager = signInManager;
        private readonly UserManager<User> _userManager = userManager;
        private readonly ILogger<AccountController> _logger = logger;

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Dashboard");

            return View(new LoginVM { ReturnUrl = returnUrl });
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginVM model)
        {
            if (!ModelState.IsValid)
            {
                this.Warning(MessageString.ValidationError);
                return View(model);
            }

            try
            {
                var user = model.UserName.Contains('@')
                    ? await _userManager.FindByEmailAsync(model.UserName)
                    : await _userManager.FindByNameAsync(model.UserName);

                if (user == null || !user.IsActive || user.DeletedOn != null)
                {
                    this.Danger(MessageString.LoginError);
                    return View(model);
                }

                // Identity's default principal factory emits NameIdentifier as the FIRST claim (then Name,
                // Email, SecurityStamp, Role), so the repo's User.Claims.FirstOrDefault() convention still
                // holds — and keeping the security-stamp claim stops the cookie being rejected after 30 min.
                var result = await _signInManager.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
                if (result.Succeeded)
                {
                    // Patient accounts belong in the portal, whichever sign-in page they used.
                    var roles = await _userManager.GetRolesAsync(user);
                    if (roles.Count == 1 && roles[0] == ApplicationRole.Patient)
                        return Redirect("/portal/home");
                    if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                        return LocalRedirect(model.ReturnUrl);
                    return RedirectToAction("Index", "Dashboard");
                }

                this.Danger(result.IsLockedOut ? MessageString.LockedOut : MessageString.InvalidLogin);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                this.Danger(MessageString.ServerError);
            }
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction(nameof(Login));
        }

        /// <summary>Invite link from Admin › Staff: a new staff member chooses their password.</summary>
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> SetPassword(string? userId, string? token)
        {
            var model = new SetPasswordVM { UserId = userId ?? string.Empty, Token = token ?? string.Empty };
            ViewBag.LinkValid = await LoadInviteAsync(model);
            return View(model);
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetPassword(SetPasswordVM model)
        {
            try
            {
                if (!await LoadInviteAsync(model))
                {
                    ViewBag.LinkValid = false;
                    return View(model);
                }
                ViewBag.LinkValid = true;
                if (!ModelState.IsValid)
                {
                    this.Warning(MessageString.ValidationError);
                    return View(model);
                }

                var user = (await _userManager.FindByIdAsync(model.UserId))!;
                var result = await _userManager.ResetPasswordAsync(user, model.Token, model.Password);
                if (!result.Succeeded)
                {
                    foreach (var e in result.Errors) ModelState.AddModelError(nameof(model.Password), e.Description);
                    this.Danger(string.Join(" ", result.Errors.Select(e => e.Description)));
                    return View(model);
                }
                user.EmailConfirmed = true;
                user.UpdatedOn = DateTime.Now;
                await _userManager.UpdateAsync(user);

                this.Success("Your password is set. Sign in to get started.");
                return RedirectToAction(nameof(Login));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                this.Danger(MessageString.ServerError);
                ViewBag.LinkValid = true;
                return View(model);
            }
        }

        /// <summary>True when the link belongs to an active account that has no password yet and the token is still valid.</summary>
        private async Task<bool> LoadInviteAsync(SetPasswordVM model)
        {
            if (string.IsNullOrEmpty(model.UserId) || string.IsNullOrEmpty(model.Token)) return false;
            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user == null || !user.IsActive || user.DeletedOn != null || user.PasswordHash != null) return false;
            var ok = await _userManager.VerifyUserTokenAsync(user, _userManager.Options.Tokens.PasswordResetTokenProvider,
                                                            UserManager<User>.ResetPasswordTokenPurpose, model.Token);
            model.Name = user.Name;
            model.UserName = user.UserName;
            return ok;
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }
    }
}
