using Core.Constants;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;

namespace MediSlot.Controllers
{
    /// <summary>Specializations list (Admin › Specializations): add, and remove when no doctor uses it.</summary>
    [Authorize(Roles = ApplicationRole.Admin)]
    public class SpecializationController(ISpecializationService specializationService) : BaseController
    {
        private readonly ISpecializationService _specializationService = specializationService;

        public async Task<IActionResult> Index() => View(await _specializationService.List());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(string? name, string? returnUrl = null)
        {
            _specializationService.UserId = CurrentUserId;
            var result = await _specializationService.Add(name ?? string.Empty);
            if (result.Success) this.Success(result.Message!); else this.Danger(result.Message!);
            return Back(returnUrl);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(int id, string? returnUrl = null)
        {
            _specializationService.UserId = CurrentUserId;
            var result = await _specializationService.Remove(id);
            if (result.Success) this.Success(result.Message!); else this.Danger(result.Message!);
            return Back(returnUrl);
        }

        private IActionResult Back(string? returnUrl) =>
            !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }
}
