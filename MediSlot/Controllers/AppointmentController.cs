using Core.Constants;
using Core.Data.DTO;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;
using Service.Services;

namespace MediSlot.Controllers
{
    /// <summary>Booking wizard and appointment pages.</summary>
    [Authorize(Roles = ApplicationRole.Staff)]
    public partial class AppointmentController(IAppointmentService appointmentService, IDoctorService doctorService, IBillingService billingService) : BaseController
    {
        private readonly IAppointmentService _appointmentService = appointmentService;
        private readonly IDoctorService _doctorService = doctorService;
        private readonly IBillingService _billingService = billingService;

        /// <summary>Book appointment: every step is a GET with the choices so far in the query string.</summary>
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Book([FromQuery] BookingQueryVM query)
        {
            var vm = await _appointmentService.Booking(query, DateTime.Now);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Book(BookingFormVM model)
        {
            _appointmentService.UserId = CurrentUserId;
            model.Source = "desk";
            var now = DateTime.Now;
            var result = await _appointmentService.Book(model, now);
            if (result.Success)
                return Redirect($"/appointment/booked?id={(int)result.Data}");

            var query = new BookingQueryVM
            {
                PatientId = model.PatientId,
                Type = model.Type,
                DoctorId = model.DoctorId,
                Date = model.Start.Date,
                Time = model.Start.ToString("HH:mm"),
                Step = 5
            };
            var vm = await _appointmentService.Booking(query, now);
            if (result.Message == AppointmentService.SlotTaken)
            {
                // Conflict variant: the review stays on screen with the time struck through and the nearest free times.
                vm.Conflict = true;
                vm.Step = 5;
                vm.Alternatives = result.Data as List<DateTime> ?? vm.Alternatives;
                Response.StatusCode = StatusCodes.Status409Conflict;
            }
            else
            {
                vm.Error = result.Message;
            }
            return View(vm);
        }

        /// <summary>Done state after booking.</summary>
        [Authorize(Roles = ApplicationRole.FrontDesk)]
        public async Task<IActionResult> Booked(int id)
        {
            var appt = await _appointmentService.Summary(id);
            if (appt == null)
            {
                this.Danger(MessageString.NotFound);
                return Redirect("/appointment/book");
            }
            return View(appt);
        }
    }
}
