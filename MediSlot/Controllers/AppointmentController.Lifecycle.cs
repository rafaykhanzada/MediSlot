using Core.Constants;
using Core.Data.DTO;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Mvc;
using Service.Services;

namespace MediSlot.Controllers
{
    /// <summary>Appointment detail, status changes, reschedule, calendar and the doctor queue.</summary>
    public partial class AppointmentController
    {
        private bool IsFrontDesk => User.IsInRole(ApplicationRole.Admin) || User.IsInRole(ApplicationRole.Receptionist);

        /// <summary>The signed-in doctor's own profile id (null for admin / reception).</summary>
        private async Task<int?> OwnDoctorIdAsync() =>
            User.IsInRole(ApplicationRole.Doctor) && !IsFrontDesk ? (await _doctorService.GetByUser(CurrentUserId))?.Id : null;

        private async Task<ActorScope> ScopeAsync() => new(IsFrontDesk, await OwnDoctorIdAsync());

        private string Back(string? returnUrl, int id) =>
            !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : $"/appointment/details?id={id}";

        /// <summary>Appointment detail (status stepper, actions, activity log). ?blocked= shows the "reloaded" toast after a refused action.</summary>
        public async Task<IActionResult> Details(int id, string? blocked)
        {
            var vm = await _appointmentService.Detail(id, DateTime.Now);
            if (vm == null)
            {
                this.Danger(MessageString.NotFound);
                return Redirect("/appointment/calendar");
            }
            if (!string.IsNullOrEmpty(blocked))
                this.Danger($"Showing the latest status: {AppointmentService.StatusLabel(vm.Status)}. Allowed transitions: {AppointmentService.AllowedText(vm.Status)}.");
            ViewData["CanFrontDesk"] = IsFrontDesk;
            ViewData["OwnDoctorId"] = await OwnDoctorIdAsync();
            ViewData["Invoice"] = await _billingService.ForAppointment(id);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Transition(TransitionFormVM model)
        {
            _appointmentService.UserId = CurrentUserId;
            var result = await _appointmentService.Transition(model, await ScopeAsync(), DateTime.Now);
            var back = Back(model.ReturnUrl, model.Id);
            if (result.Success)
            {
                this.Success(result.Message ?? "Saved.");
                return Redirect(back);
            }
            if (result.Message == AppointmentService.Stale && result.Data is BlockedTransitionVM blocked)
            {
                // Out-of-date page: on the detail page show the "Transition blocked" dialog over the page as it was.
                if (back.StartsWith("/appointment/details", StringComparison.OrdinalIgnoreCase))
                    return await BlockedView(model.Id, blocked, model.Seen);
                this.Danger(blocked.Message);
                return Redirect(back);
            }
            this.Danger(result.Message ?? MessageString.ServerError);
            return Redirect(back);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reschedule(RescheduleFormVM model)
        {
            _appointmentService.UserId = CurrentUserId;
            var result = await _appointmentService.Reschedule(model, await ScopeAsync(), DateTime.Now);
            if (result.Success) this.Success(result.Message ?? "Saved.");
            else if (result.Message == AppointmentService.Stale && result.Data is BlockedTransitionVM blocked)
                return await BlockedView(model.Id, blocked, model.Seen);
            else this.Danger(result.Message ?? MessageString.ServerError);
            return Redirect($"/appointment/details?id={model.Id}");
        }

        /// <summary>The page as the user last saw it (older status), with the blocked dialog open.</summary>
        private async Task<IActionResult> BlockedView(int id, BlockedTransitionVM blocked, string seen)
        {
            var vm = await _appointmentService.Detail(id, DateTime.Now);
            if (vm == null) return Redirect("/appointment/calendar");
            vm.Blocked = blocked;
            ViewData["CanFrontDesk"] = IsFrontDesk;
            ViewData["OwnDoctorId"] = await OwnDoctorIdAsync();
            ViewData["Invoice"] = await _billingService.ForAppointment(id);
            Response.StatusCode = StatusCodes.Status409Conflict;
            return View("Details", vm);
        }

        /// <summary>Calendar: day view (doctor columns) or week view. Doctors see their own schedule.</summary>
        public async Task<IActionResult> Calendar(DateTime? date, string? view)
        {
            var own = await OwnDoctorIdAsync();
            var vm = await _appointmentService.Calendar(date, view, own, DateTime.Now);
            vm.CanBook = IsFrontDesk;
            ViewData["Nav"] = "calendar";
            return View(vm);
        }

        /// <summary>Today's queue. Doctors see their own; front desk picks a doctor.</summary>
        public async Task<IActionResult> Queue(int? doctorId)
        {
            var own = await OwnDoctorIdAsync();
            var now = DateTime.Now;
            var options = IsFrontDesk ? await _doctorService.Options() : [];
            var id = own ?? doctorId ?? options.FirstOrDefault()?.Id;
            if (id == null)
            {
                this.Warning("No doctor profile is linked to your account.");
                return Redirect("/dashboard/index");
            }
            var vm = await _appointmentService.Queue(id.Value, now);
            if (vm == null)
            {
                this.Danger(MessageString.NotFound);
                return Redirect("/appointment/queue");
            }
            vm.Doctors = options;
            vm.IsOwn = own == id;
            ViewData["Nav"] = "queue";
            return View(vm);
        }
    }
}
