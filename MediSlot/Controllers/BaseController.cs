using MediSlot.Models;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace MediSlot.Controllers
{
    public class BaseController : Controller
    {
        /// <summary>
        /// Id of the signed-in user. Equivalent to the repo's <c>User.Claims.FirstOrDefault()!.Value</c>,
        /// but looks the claim up by type instead of relying on claim order (G12).
        /// Assign it to <c>service.UserId</c> in every write action (G9).
        /// </summary>
        protected string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        protected DataTableModel DataTable()
        {
            var model = new DataTableModel();
            model.Draw = HttpContext.Request.Form["draw"].FirstOrDefault();
            var start = Request.Form["start"].FirstOrDefault();
            var length = Request.Form["length"].FirstOrDefault();
            var sortColumn = Request.Form["order[0][column]"].FirstOrDefault();
            var sortColumnDirection = Request.Form["order[0][dir]"].FirstOrDefault();
            model.PageSize = length != "-1" ? Convert.ToInt32(length) : 100000;
            int skip = start != null ? Convert.ToInt32(start) : 0;
            if (skip > 0) { model.PageIndex = skip / model.PageSize; }

            return model;
        }
    }
}
