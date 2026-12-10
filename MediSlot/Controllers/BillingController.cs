using Core.Constants;
using Core.Contants;
using Core.Data.DTO;
using Core.Data.Entities;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;
using Service.Services;

namespace MediSlot.Controllers
{
    /// <summary>Visit record &amp; bill, printable invoice, billing list and the doctor's visit records.</summary>
    [Authorize(Roles = ApplicationRole.Staff)]
    public class BillingController(IBillingService billingService, IAppointmentService appointmentService, IDoctorService doctorService) : BaseController
    {
        private readonly IBillingService _billingService = billingService;
        private readonly IAppointmentService _appointmentService = appointmentService;
        private readonly IDoctorService _doctorService = doctorService;

        private bool IsAdmin => User.IsInRole(ApplicationRole.Admin);
        private bool IsFrontDesk => IsAdmin || User.IsInRole(ApplicationRole.Receptionist);

        private async Task<int?> OwnDoctorIdAsync() =>
            User.IsInRole(ApplicationRole.Doctor) && !IsFrontDesk ? (await _doctorService.GetByUser(CurrentUserId))?.Id : null;

        /// <summary>Visit record &amp; bill. The doctor writes the record here and completes the visit.</summary>
        public async Task<IActionResult> Visit(int appointmentId)
        {
            var own = await OwnDoctorIdAsync();
            var vm = await LoadVisitAsync(appointmentId, own);
            if (vm == null)
            {
                this.Danger(MessageString.NotFound);
                return Redirect("/appointment/calendar");
            }
            if (vm.Status is not (AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation or AppointmentStatus.Completed))
            {
                this.Information($"The visit record opens once the patient is checked in. This appointment is {AppointmentService.StatusLabel(vm.Status)}.");
                return Redirect($"/appointment/details?id={appointmentId}");
            }
            ViewData["Nav"] = own != null ? "queue" : "billing";
            return View(vm);
        }

        private async Task<VisitPageVM?> LoadVisitAsync(int appointmentId, int? ownDoctorId)
        {
            var vm = await _billingService.VisitPage(appointmentId, false, IsFrontDesk, DateTime.Now);
            if (vm == null) return null;
            if (vm.IsCompleted && vm.Invoice == null)
            {
                // Visits completed before billing existed get their bill on first view.
                _billingService.UserId = CurrentUserId;
                await _billingService.FinaliseAsync(appointmentId);
            }
            var canEdit = IsAdmin || ownDoctorId == vm.DoctorId;
            return await _billingService.VisitPage(appointmentId, canEdit, IsFrontDesk, DateTime.Now);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Visit(VisitFormVM model)
        {
            var own = await OwnDoctorIdAsync();
            var page = await _billingService.VisitPage(model.AppointmentId, true, IsFrontDesk, DateTime.Now);
            if (page == null) return NotFound();
            if (!IsAdmin && own != page.DoctorId)
            {
                this.Danger("Only the patient's doctor can write the visit record.");
                return Redirect($"/billing/visit?appointmentId={model.AppointmentId}");
            }

            _billingService.UserId = CurrentUserId;
            var saved = await _billingService.SaveVisit(model, DateTime.Now);
            if (!saved.Success)
            {
                // Show the form again with what was typed.
                page.Form = model;
                page.CanEdit = page.Status is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation;
                ViewData["Error"] = saved.Message;
                ViewData["Nav"] = own != null ? "queue" : "billing";
                Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
                return View(page);
            }

            if (model.Action == "complete")
            {
                _appointmentService.UserId = CurrentUserId;
                var done = await _appointmentService.Transition(new TransitionFormVM
                {
                    Id = model.AppointmentId,
                    To = AppointmentStatus.Completed,
                    Seen = model.Seen ?? page.Status
                }, new ActorScope(IsFrontDesk, own), DateTime.Now);
                if (!done.Success)
                {
                    this.Danger(done.Data is BlockedTransitionVM b ? b.Message : done.Message ?? MessageString.ServerError);
                    return Redirect($"/billing/visit?appointmentId={model.AppointmentId}");
                }
                // Already on the visit & bill page, so the next step is printing the invoice.
                var bill = await _billingService.ForAppointment(model.AppointmentId);
                this.Toast(AlertStyles.Success, "Visit completed",
                    bill != null ? $"Visit record and invoice {bill.Number} are ready to print." : "The bill was generated automatically.",
                    $"{page.Code} · {page.PatientName}",
                    bill == null ? [] : [new AlertAction { Label = "Print invoice", Url = $"/billing/invoice?id={bill.Id}", Primary = true }]);
            }
            else
            {
                this.Success(saved.Message ?? "Saved.");
            }
            return Redirect($"/billing/visit?appointmentId={model.AppointmentId}");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Extras(ExtrasFormVM model, int appointmentId)
        {
            _billingService.UserId = CurrentUserId;
            var result = await _billingService.SetExtras(model);
            if (result.Success) this.Success(result.Message ?? "Saved.");
            else this.Danger(result.Message ?? MessageString.ServerError);
            return Redirect($"/billing/visit?appointmentId={appointmentId}");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Pay(PayFormVM model)
        {
            _billingService.UserId = CurrentUserId;
            var result = await _billingService.Pay(model, DateTime.Now);
            if (result.Success) this.Success(result.Message ?? "Paid.");
            else this.Danger(result.Message ?? MessageString.ServerError);
            var back = !string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl : "/billing/index";
            return Redirect(back);
        }

        /// <summary>Printable A4 invoice (print or save as PDF from the browser).</summary>
        public async Task<IActionResult> Invoice(int id)
        {
            var vm = await _billingService.Invoice(id);
            if (vm == null)
            {
                this.Danger(MessageString.NotFound);
                return Redirect(IsFrontDesk ? "/billing/index" : "/dashboard/index");
            }
            return View(vm);
        }

        /// <summary>Billing list: invoices with payment status.</summary>
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Index([FromQuery] BillingFilterVM filter)
        {
            var vm = await _billingService.List(filter, DateTime.Now);
            ViewData["Nav"] = "billing";
            return View(vm);
        }

        /// <summary>Doctor's visit records.</summary>
        public async Task<IActionResult> Visits(string? q, int page = 1, int? doctorId = null)
        {
            var own = await OwnDoctorIdAsync();
            var id = own ?? doctorId;
            if (id == null)
            {
                this.Information("Pick a doctor's queue or open a patient to see visit records.");
                return Redirect("/billing/index");
            }
            var vm = await _billingService.DoctorVisits(id.Value, q, page);
            ViewData["Nav"] = "visits";
            ViewData["DoctorId"] = own == null ? id : null;
            return View(vm);
        }
    }
}
