using Core.Data.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Service.IServices;
using Service.Services;
using System.Security.Claims;

namespace MediSlot.Controllers
{
    /// <summary>
    /// Notification centre: the top-bar slide-over (/notification/panel, loaded by site.js) and the same list as a
    /// page (/notification/index) for the sidebar item and for browsers without JavaScript.
    /// </summary>
    [Authorize]
    public class NotificationController(INotificationService notificationService) : BaseController
    {
        private readonly INotificationService _notificationService = notificationService;

        private Task<NotificationScope> ScopeAsync() =>
            _notificationService.ScopeAsync(CurrentUserId, User.FindAll(ClaimTypes.Role).Select(c => c.Value));

        public async Task<IActionResult> Index([FromQuery] NotificationFilterVM filter)
        {
            var vm = await _notificationService.List(CurrentUserId, await ScopeAsync(), filter, DateTime.Now);
            ViewData["Nav"] = "notifications";
            ViewData["Mode"] = "page";
            return View(vm);
        }

        /// <summary>The slide-over's content (partial HTML).</summary>
        public async Task<IActionResult> Panel([FromQuery] NotificationFilterVM filter)
        {
            var vm = await _notificationService.List(CurrentUserId, await ScopeAsync(), filter, DateTime.Now);
            ViewData["Mode"] = "panel";
            return PartialView("_NotificationPanel", vm);
        }

        /// <summary>Marks one notification read, or unread again (the design's row toggle).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Toggle(int id, string? returnUrl)
        {
            await _notificationService.ToggleRead(id, CurrentUserId, await ScopeAsync(), DateTime.Now);
            return Redirect(Back(returnUrl));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReadAll(string? returnUrl)
        {
            await _notificationService.MarkAllRead(CurrentUserId, await ScopeAsync(), DateTime.Now);
            return Redirect(Back(returnUrl));
        }

        private string Back(string? returnUrl) =>
            !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            && (returnUrl.StartsWith("/notification/", StringComparison.OrdinalIgnoreCase) || returnUrl.StartsWith("/portal", StringComparison.OrdinalIgnoreCase))
                ? returnUrl
                : "/notification/index";

        /// <summary>Filter link used by the views (keeps the other filters).</summary>
        public static string Link(string basePath, NotificationFilterVM f, string? tab = null, string? who = null, bool? unread = null)
        {
            var q = new Dictionary<string, string?>();
            var t = tab ?? f.Tab;
            var w = who ?? f.Who;
            if (t is not null and not "all") q["tab"] = t;
            if (w is not null and not "all") q["who"] = w;
            if (unread ?? f.Unread) q["unread"] = "true";
            return QueryHelpers.AddQueryString(basePath, q);
        }
    }
}
