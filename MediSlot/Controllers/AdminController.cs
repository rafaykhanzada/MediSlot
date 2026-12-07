using Core.Constants;
using Core.Data.DTO;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;

namespace MediSlot.Controllers
{
    /// <summary>Admin › Staff &amp; settings: staff accounts (invite, edit, deactivate) and specializations.</summary>
    [Authorize(Roles = ApplicationRole.Admin)]
    public class AdminController(IStaffService staffService, ISpecializationService specializationService) : BaseController
    {
        private readonly IStaffService _staffService = staffService;
        private readonly ISpecializationService _specializationService = specializationService;

        private const string InviteKey = "Admin.InviteLink";
        private const string InviteNameKey = "Admin.InviteName";

        public async Task<IActionResult> Index(string? role = null) => await Page(role, null);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Invite(StaffFormVM model)
        {
            model.Id = null;
            if (model.Role == "doctor" && model.SpecializationId is null)
                ModelState.AddModelError(nameof(model.SpecializationId), "Choose a specialization");
            if (!ModelState.IsValid)
            {
                this.Warning(MessageString.ValidationError);
                return await Page(null, model);
            }

            _staffService.UserId = CurrentUserId;
            var result = await _staffService.Invite(model);
            if (!result.Success)
            {
                this.Danger(result.Message!);
                return await Page(null, model);
            }
            KeepInvite((StaffInviteVM)result.Data);
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Edit a receptionist or admin. Doctors are edited on their doctor profile.</summary>
        public async Task<IActionResult> Edit(string id)
        {
            var result = await _staffService.Get(id);
            if (!result.Success)
            {
                this.Danger(result.Message!);
                return RedirectToAction(nameof(Index));
            }
            if (result.Data is int doctorId)
                return Redirect($"/doctor/edit?id={doctorId}");
            return View("Edit", (StaffFormVM)result.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, StaffFormVM model)
        {
            model.Id = id;
            if (!ModelState.IsValid)
            {
                this.Warning(MessageString.ValidationError);
                return View("Edit", model);
            }
            _staffService.UserId = CurrentUserId;
            var result = await _staffService.Update(model);
            if (!result.Success)
            {
                this.Danger(result.Message!);
                return View("Edit", model);
            }
            this.Success(result.Message!);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deactivate(string id, string? role = null) => await SetActive(id, false, role);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reactivate(string id, string? role = null) => await SetActive(id, true, role);

        /// <summary>A fresh invite link for someone who hasn't set a password yet.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> InviteLink(string id, string? role = null)
        {
            _staffService.UserId = CurrentUserId;
            var result = await _staffService.RenewInvite(id);
            if (result.Success) KeepInvite((StaffInviteVM)result.Data);
            else this.Danger(result.Message!);
            return RedirectToAction(nameof(Index), new { role });
        }

        private async Task<IActionResult> SetActive(string id, bool active, string? role)
        {
            _staffService.UserId = CurrentUserId;
            var result = await _staffService.SetActive(id, active);
            if (result.Success) this.Success(result.Message!); else this.Danger(result.Message!);
            return RedirectToAction(nameof(Index), new { role });
        }

        private void KeepInvite(StaffInviteVM invite)
        {
            TempData[InviteNameKey] = invite.Name;
            TempData[InviteKey] = Url.Action("SetPassword", "Account", new { userId = invite.UserId, token = invite.Token }, Request.Scheme);
        }

        private async Task<IActionResult> Page(string? role, StaffFormVM? form)
        {
            _staffService.UserId = CurrentUserId;
            var result = await _staffService.List(role);
            if (!result.Success) this.Danger(result.Message!);
            var page = result.Success ? (StaffPageVM)result.Data : new StaffPageVM();
            page.Form = form ?? new StaffFormVM();
            page.Specializations = await _specializationService.List();
            ViewBag.InviteLink = TempData[InviteKey] as string;
            ViewBag.InviteName = TempData[InviteNameKey] as string;
            return View("Index", page);
        }
    }
}
