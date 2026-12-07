using Core.Constants;
using Core.Data.DTO;
using Core.Utils;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;

namespace MediSlot.Controllers
{
    /// <summary>Patients list, register / edit form and profile. Doctors can view; front desk can edit.</summary>
    [Authorize(Roles = ApplicationRole.Clinical)]
    public class PatientController(IPatientService patientService, IPortalService portalService) : BaseController
    {
        private readonly IPatientService _patientService = patientService;
        private readonly IPortalService _portalService = portalService;

        public async Task<IActionResult> Index([FromQuery] PatientFilterVM filter)
        {
            var result = await _patientService.GetList(filter);
            var model = result.Success ? (PatientListVM)result.Data : new PatientListVM { Filter = filter };
            if (!result.Success) this.Danger(result.Message!);
            return View(model);
        }

        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public IActionResult Create(string? q = null)
        {
            // "If this is a new patient, register them now — we'll carry over what you typed."
            var model = new PatientVM();
            if (!string.IsNullOrWhiteSpace(q))
            {
                if (Fmt.IsCnic(q)) model.Cnic = Fmt.Cnic(q);
                else if (Fmt.IsMobile(q)) model.Phone = Fmt.Phone(q);
                else if (Fmt.Digits(q).Length == 0) model.FullName = q.Trim();
            }
            return View("Form", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Create(PatientVM model, string? next = null)
        {
            model.Id = 0;
            return await Save(model, next);
        }

        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Edit(int id)
        {
            var result = await _patientService.Get(id);
            if (result.Success)
                return View("Form", (PatientVM)result.Data);
            this.Danger(result.Message!);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Edit(int id, PatientVM model, string? next = null)
        {
            model.Id = id;
            return await Save(model, next);
        }

        public async Task<IActionResult> Profile(int id)
        {
            var result = await _patientService.GetProfile(id);
            if (result.Success)
            {
                if (User.IsInRole(ApplicationRole.Admin) || User.IsInRole(ApplicationRole.Receptionist))
                    ViewData["PortalAccess"] = await _portalService.Access(id);
                return View((PatientProfileVM)result.Data);
            }
            this.Danger(result.Message!);
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Patient portal invite: creates the login if needed and shows a one-time set-password link to pass on.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> PortalInvite(int id)
        {
            _portalService.UserId = CurrentUserId;
            var result = await _portalService.Invite(id);
            if (result.Success && result.Data is PortalInviteVM invite)
            {
                TempData["PortalLink"] = Url.Action("SetPassword", "Portal", new { userId = invite.UserId, token = invite.Token }, Request.Scheme);
                this.Success(result.Message!);
            }
            else this.Danger(result.Message ?? MessageString.ServerError);
            return Redirect($"/patient/profile?id={id}");
        }

        /// <summary>Live duplicate check used by the form (JSON).</summary>
        [HttpGet]
        public async Task<IActionResult> CheckCnic(string? cnic, int id = 0) =>
            Json(await _patientService.CheckCnic(cnic, id));

        /// <summary>Patient picker used by booking (JSON).</summary>
        [HttpGet]
        public async Task<IActionResult> Lookup(string? q) =>
            Json(await _patientService.Lookup(q));

        private async Task<IActionResult> Save(PatientVM model, string? next)
        {
            _patientService.UserId = CurrentUserId;
            if (!ModelState.IsValid)
            {
                this.Warning(MessageString.ValidationError);
                return View("Form", model);
            }

            var result = await _patientService.CreateOrUpdate(model);
            if (!result.Success)
            {
                if (result.Data is DuplicateCheckVM)
                    ModelState.AddModelError(nameof(PatientVM.Cnic), "This CNIC already belongs to a patient");
                this.Danger(result.Message!);
                return View("Form", model);
            }

            var saved = (PatientVM)result.Data;
            this.Success(result.Message!);
            return next == "book"
                ? Redirect($"/appointment/book?patientId={saved.Id}")
                : RedirectToAction(nameof(Profile), new { id = saved.Id });
        }
    }
}
