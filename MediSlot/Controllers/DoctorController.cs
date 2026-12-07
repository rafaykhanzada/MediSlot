using Core.Constants;
using Core.Data.DTO;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;

namespace MediSlot.Controllers
{
    /// <summary>Doctors directory (all staff) and doctor profile editing (admin).</summary>
    [Authorize(Roles = ApplicationRole.Staff)]
    public class DoctorController(IDoctorService doctorService, ISpecializationService specializationService, IStaffService staffService) : BaseController
    {
        private readonly IDoctorService _doctorService = doctorService;
        private readonly IStaffService _staffService = staffService;
        private readonly ISpecializationService _specializationService = specializationService;

        public async Task<IActionResult> Index(string? spec = null, int? id = null)
        {
            var result = await _doctorService.GetDirectory(spec, id);
            if (!result.Success) this.Danger(result.Message!);
            return View(result.Success ? (DoctorDirectoryVM)result.Data : new DoctorDirectoryVM());
        }

        /// <summary>A doctor's own profile and availability (sidebar "Availability").</summary>
        public async Task<IActionResult> Mine()
        {
            var me = await _doctorService.GetByUser(CurrentUserId);
            if (me == null)
            {
                this.Information("Your account isn't linked to a doctor profile yet.");
                return RedirectToAction(nameof(Index));
            }
            return RedirectToAction(nameof(Index), new { id = me.Id });
        }

        [Authorize(Roles = ApplicationRole.Admin)]
        public async Task<IActionResult> Create()
        {
            await LoadSpecializations();
            return View("Form", new DoctorVM());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.Admin)]
        public async Task<IActionResult> Create(DoctorVM model)
        {
            model.Id = 0;
            model.UserId = null;
            return await Save(model);
        }

        [Authorize(Roles = ApplicationRole.Admin)]
        public async Task<IActionResult> Edit(int id)
        {
            var result = await _doctorService.Get(id);
            if (!result.Success)
            {
                this.Danger(result.Message!);
                return RedirectToAction(nameof(Index));
            }
            await LoadSpecializations();
            return View("Form", (DoctorVM)result.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.Admin)]
        public async Task<IActionResult> Edit(int id, DoctorVM model)
        {
            model.Id = id;
            return await Save(model);
        }

        private async Task<IActionResult> Save(DoctorVM model)
        {
            _doctorService.UserId = CurrentUserId;
            if (!ModelState.IsValid)
            {
                await LoadSpecializations();
                this.Warning(MessageString.ValidationError);
                return View("Form", model);
            }
            var result = await _doctorService.Save(model);
            if (!result.Success)
            {
                await LoadSpecializations();
                this.Danger(result.Message!);
                return View("Form", model);
            }
            // Keep the linked sign-in account's name / email / mobile in step with the profile.
            _staffService.UserId = CurrentUserId;
            await _staffService.SyncDoctorAccount((int)result.Data);
            this.Success(result.Message!);
            return RedirectToAction(nameof(Index), new { id = (int)result.Data });
        }

        private async Task LoadSpecializations() =>
            ViewBag.Specializations = await _specializationService.List();
    }
}
