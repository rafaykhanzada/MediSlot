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

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }
    }
}
