using Core.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Service.IServices;

namespace MediSlot.Controllers
{
    [Authorize]
    public class DashboardController(IAppointmentService appointmentService) : BaseController
    {
        private readonly IAppointmentService _appointmentService = appointmentService;

        /// <summary>Reception / admin overview with live data. Doctors start on their queue; patients on the portal.</summary>
        public async Task<IActionResult> Index(string? filter)
        {
            if (User.IsInRole(ApplicationRole.Patient) && !User.IsInRole(ApplicationRole.Admin) && !User.IsInRole(ApplicationRole.Receptionist) && !User.IsInRole(ApplicationRole.Doctor))
                return Redirect("/portal/home");
            if (User.IsInRole(ApplicationRole.Doctor) && !User.IsInRole(ApplicationRole.Admin) && !User.IsInRole(ApplicationRole.Receptionist))
                return Redirect("/appointment/queue");
            if (!User.IsInRole(ApplicationRole.Admin) && !User.IsInRole(ApplicationRole.Receptionist))
                return View("Empty");

            var vm = await _appointmentService.Dashboard(filter, DateTime.Now);
            vm.CanAct = true;
            return View(vm);
        }
    }
}
