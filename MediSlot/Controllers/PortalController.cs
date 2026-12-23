using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using MediSlot.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Service.IServices;
using Service.Services;

namespace MediSlot.Controllers
{
    /// <summary>
    /// Patient portal (PortalMobile artboard), mobile-first: sign in with CNIC or mobile, home (upcoming
    /// appointment, reminders, last visit), visits &amp; bills, alerts, booking and cancelling.
    /// Only Patient-role accounts linked to a patient record get in; staff accounts are sent to their dashboard.
    /// </summary>
    [AllowAnonymous]
    public class PortalController(
        IPortalService portalService,
        IAppointmentService appointmentService,
        IBillingService billingService,
        SignInManager<User> signInManager,
        UserManager<User> userManager,
        ILogger<PortalController> logger) : BaseController
    {
        private readonly IPortalService _portalService = portalService;
        private readonly IAppointmentService _appointmentService = appointmentService;
        private readonly IBillingService _billingService = billingService;
        private readonly SignInManager<User> _signInManager = signInManager;
        private readonly UserManager<User> _userManager = userManager;
        private readonly ILogger<PortalController> _logger = logger;

        private const string LangCookie = "ms-portal-lang";
        private static readonly string[] Open = ["Login", "SetPassword", "Lang"];
        private PortalShellVM _shell = new();

        private bool IsPatient => User.Identity?.IsAuthenticated == true && User.IsInRole(ApplicationRole.Patient);
        private string CurrentLang => Request.Cookies[LangCookie] == "ur" ? "ur" : "en";

        /// <summary>Every screen except sign-in needs a signed-in patient; the shell (name, unread count) is loaded once here.</summary>
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var action = context.RouteData.Values["action"]?.ToString() ?? string.Empty;
            if (!Open.Contains(action, StringComparer.OrdinalIgnoreCase))
            {
                if (!IsPatient)
                {
                    context.Result = User.Identity?.IsAuthenticated == true
                        ? Redirect("/dashboard/index")
                        : Redirect("/portal/login?returnUrl=" + Uri.EscapeDataString(Request.Path + Request.QueryString));
                    return;
                }
                var shell = await _portalService.Shell(CurrentUserId, CurrentLang, DateTime.Now);
                if (shell == null)
                {
                    await _signInManager.SignOutAsync();
                    this.Danger("This sign-in isn't linked to a patient record. Please contact the clinic.");
                    context.Result = Redirect("/portal/login");
                    return;
                }
                _shell = shell;
                ViewData["Shell"] = shell;
            }
            await next();
        }

        // ------------------------------------------------------------------ Sign-in

        [HttpGet]
        public IActionResult Login(string? returnUrl)
        {
            if (IsPatient) return Redirect("/portal/home");
            if (User.Identity?.IsAuthenticated == true) return Redirect("/dashboard/index");
            ViewData["Lang"] = CurrentLang;
            return View(new PortalLoginVM { ReturnUrl = returnUrl });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(PortalLoginVM model)
        {
            ViewData["Lang"] = CurrentLang;
            if (string.IsNullOrWhiteSpace(model.Login) || string.IsNullOrEmpty(model.Password))
            {
                ViewData["Error"] = "Enter your CNIC or mobile number and your password.";
                return View(model);
            }
            try
            {
                var user = await _portalService.FindLoginAsync(model.Login);
                if (user != null)
                {
                    var result = await _signInManager.PasswordSignInAsync(user, model.Password, isPersistent: true, lockoutOnFailure: true);
                    if (result.Succeeded)
                    {
                        // The portal speaks the language the patient chose for their reminders.
                        SetLangCookie(await _portalService.ReminderLanguage(user.Id));
                        var back = !string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl) && model.ReturnUrl.StartsWith("/portal/", StringComparison.OrdinalIgnoreCase)
                            ? model.ReturnUrl : "/portal/home";
                        return LocalRedirect(back);
                    }
                    if (result.IsLockedOut)
                    {
                        ViewData["Error"] = "Too many attempts. Try again in a few minutes.";
                        return View(model);
                    }
                }
                ViewData["Error"] = "That CNIC / mobile number and password don't match. Ask the clinic reception if you don't have portal access yet.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                ViewData["Error"] = MessageString.ServerError;
            }
            model.Password = null;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return Redirect("/portal/login");
        }

        /// <summary>Portal invite link from the front desk: the patient chooses a password.</summary>
        [HttpGet]
        public async Task<IActionResult> SetPassword(string? userId, string? token)
        {
            var model = new SetPasswordVM { UserId = userId ?? string.Empty, Token = token ?? string.Empty };
            ViewData["Lang"] = CurrentLang;
            ViewBag.LinkValid = await LoadInviteAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetPassword(SetPasswordVM model)
        {
            ViewData["Lang"] = CurrentLang;
            if (!await LoadInviteAsync(model))
            {
                ViewBag.LinkValid = false;
                return View(model);
            }
            ViewBag.LinkValid = true;
            if (!ModelState.IsValid) return View(model);

            var user = (await _userManager.FindByIdAsync(model.UserId))!;
            var result = await _userManager.ResetPasswordAsync(user, model.Token, model.Password);
            if (!result.Succeeded)
            {
                foreach (var e in result.Errors) ModelState.AddModelError(nameof(model.Password), e.Description);
                return View(model);
            }
            user.UpdatedOn = DateTime.Now;
            await _userManager.UpdateAsync(user);
            this.Success("Your password is set. Sign in with your CNIC or mobile number.");
            return Redirect("/portal/login");
        }

        private async Task<bool> LoadInviteAsync(SetPasswordVM model)
        {
            if (string.IsNullOrEmpty(model.UserId) || string.IsNullOrEmpty(model.Token)) return false;
            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user == null || !user.IsActive || user.DeletedOn != null || user.PasswordHash != null) return false;
            if (!await _userManager.IsInRoleAsync(user, ApplicationRole.Patient)) return false;
            var ok = await _userManager.VerifyUserTokenAsync(user, _userManager.Options.Tokens.PasswordResetTokenProvider,
                                                            UserManager<User>.ResetPasswordTokenPurpose, model.Token);
            model.Name = user.Name;
            return ok;
        }

        private void SetLangCookie(string? lang) =>
            Response.Cookies.Append(LangCookie, lang == "ur" ? "ur" : "en",
                new CookieOptions { Expires = DateTimeOffset.Now.AddYears(1), HttpOnly = true, SameSite = SameSiteMode.Lax, IsEssential = true });

        /// <summary>English / Urdu toggle in the header. For a signed-in patient it is also their reminder language.</summary>
        [HttpGet]
        public async Task<IActionResult> Lang(string? lang, string? returnUrl)
        {
            SetLangCookie(lang);
            if (IsPatient) await _portalService.SetReminderLanguage(CurrentUserId, lang == "ur" ? "ur" : "en");
            return Redirect(!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/portal/home");
        }

        // ------------------------------------------------------------------ Screens

        public async Task<IActionResult> Home()
        {
            ViewData["Tab"] = "home";
            return View(await _portalService.Home(_shell, CurrentUserId, DateTime.Now));
        }

        public async Task<IActionResult> Visits()
        {
            ViewData["Tab"] = "visits";
            return View(await _portalService.Visits(_shell, DateTime.Now));
        }

        public async Task<IActionResult> Alerts([FromServices] INotificationService notifications, string? tab, bool unread = false)
        {
            ViewData["Tab"] = "alerts";
            var filter = new NotificationFilterVM { Tab = tab is NotificationType.Reminder or NotificationType.Status ? tab : "all", Unread = unread };
            var list = await notifications.List(CurrentUserId, new NotificationScope(false, null, _shell.PatientId), filter, DateTime.Now);
            return View(new PortalAlertsVM { Shell = _shell, List = list });
        }

        /// <summary>Every bill on the patient's account: money due first, then paid and voided ones.</summary>
        public async Task<IActionResult> Bills()
        {
            ViewData["Tab"] = "bills";
            var all = await _billingService.ForPatient(_shell.PatientId);
            var due = all.Where(b => b.Status is InvoiceStatus.Unpaid or InvoiceStatus.Partial).ToList();
            return View(new PortalBillsVM
            {
                Shell = _shell,
                Due = due,
                Settled = all.Except(due).ToList(),
                Outstanding = due.Sum(b => Math.Max(0, b.Total - b.Paid))
            });
        }

        /// <summary>One of the patient's own visits: the doctor's record, prescription and bill, read-only.</summary>
        public async Task<IActionResult> Visit(int id)
        {
            ViewData["Tab"] = "visits";
            var visit = await _portalService.OwnsAppointment(_shell.PatientId, id)
                ? await _billingService.VisitPage(id, canEdit: false, canBill: false, DateTime.Now)
                : null;
            if (visit == null || visit.PatientId != _shell.PatientId)
            {
                this.Danger("That visit isn't on your account.");
                return Redirect("/portal/visits");
            }
            return View(new PortalVisitDetailVM { Shell = _shell, Visit = visit });
        }

        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            ViewData["Tab"] = "profile";
            var vm = await _portalService.Profile(_shell);
            if (vm == null) return Redirect("/portal/home");
            return View(vm);
        }

        /// <summary>Save the patient's own contact details (mobile, address, emergency contact, reminder language).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(PortalContactVM contact)
        {
            ViewData["Tab"] = "profile";
            var errors = await _portalService.UpdateContact(_shell.PatientId, contact);
            if (errors.Count == 0)
            {
                // The greeting and reminder wording follow the language chosen here.
                SetLangCookie(contact.ReminderLanguage);
                this.Success("Your details are saved.");
                return Redirect("/portal/profile");
            }
            var vm = await _portalService.Profile(_shell);
            if (vm == null) return Redirect("/portal/home");
            foreach (var (key, message) in errors) ModelState.AddModelError(key, message);
            vm.Contact = contact;   // keep what they typed
            ViewData["EditContact"] = true;
            return View(vm);
        }

        /// <summary>Change password from the Profile tab (the current password is required).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Password(PortalPasswordVM model)
        {
            ViewData["Tab"] = "profile";
            var vm = await _portalService.Profile(_shell);
            if (vm == null) return Redirect("/portal/home");

            if (string.IsNullOrEmpty(model.Current)) ModelState.AddModelError("Password.Current", "Enter your current password.");
            if (string.IsNullOrEmpty(model.New)) ModelState.AddModelError("Password.New", "Enter a new password.");
            else if (model.New != model.Confirm) ModelState.AddModelError("Password.Confirm", "The two new passwords don't match.");

            if (ModelState.ErrorCount == 0)
            {
                var user = await _userManager.GetUserAsync(User);
                if (user == null) return Redirect("/portal/login");
                var result = await _userManager.ChangePasswordAsync(user, model.Current!, model.New!);
                if (result.Succeeded)
                {
                    await _signInManager.RefreshSignInAsync(user);
                    this.Success("Your password is changed. Use the new one next time you sign in.");
                    return Redirect("/portal/profile");
                }
                foreach (var e in result.Errors)
                    ModelState.AddModelError(e.Code == "PasswordMismatch" ? "Password.Current" : "Password.New",
                        e.Code == "PasswordMismatch" ? "That isn't your current password." : e.Description);
            }
            vm.Password = new PortalPasswordVM();   // never echo passwords back into the form
            return View("Profile", vm);
        }

        /// <summary>The patient's own invoice, printable (same A4 layout as the clinic's).</summary>
        public async Task<IActionResult> Invoice(int id)
        {
            if (!await _portalService.OwnsInvoice(_shell.PatientId, id))
            {
                this.Danger("That bill isn't on your account.");
                return Redirect("/portal/visits");
            }
            var vm = await _billingService.Invoice(id);
            if (vm == null) return Redirect("/portal/visits");
            ViewData["Back"] = "/portal/bills";
            return View("~/Views/Billing/Invoice.cshtml", vm);
        }

        // ------------------------------------------------------------------ Book / cancel

        /// <summary>Book: doctor → date &amp; time → review. Every step is a GET with the choices so far.</summary>
        [HttpGet]
        public async Task<IActionResult> Book(string? type, string? spec, int? doctorId, DateTime? date, string? time, int? step)
        {
            ViewData["Tab"] = "home";
            var query = new BookingQueryVM
            {
                PatientId = _shell.PatientId,
                Type = type is AppointmentType.FollowUp ? AppointmentType.FollowUp : AppointmentType.Opd,
                Spec = spec,
                DoctorId = doctorId,
                Date = date,
                Time = time,
                Step = step is >= 3 and <= 5 ? step : null
            };
            var booking = await _appointmentService.Booking(query, DateTime.Now);
            if (booking.Step < 3) booking = await _appointmentService.Booking(new BookingQueryVM { PatientId = _shell.PatientId, Type = query.Type, Step = 3 }, DateTime.Now);
            return View(new PortalBookVM { Shell = _shell, Booking = booking });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Book(BookingFormVM model)
        {
            model.PatientId = _shell.PatientId;
            model.Type = model.Type == AppointmentType.FollowUp ? AppointmentType.FollowUp : AppointmentType.Opd;
            model.Source = "portal";
            model.RemindDayBefore = true;
            model.RemindHourBefore = true;
            model.SendSms = false;
            _appointmentService.UserId = CurrentUserId;
            var result = await _appointmentService.Book(model, DateTime.Now);
            if (result.Success)
            {
                this.Success("Appointment requested. The clinic will confirm it shortly.");
                return Redirect("/portal/home");
            }
            this.Danger(result.Message == AppointmentService.SlotTaken ? "That time was just taken by someone else. Please pick another time." : result.Message ?? MessageString.ServerError);
            var t = model.Start.ToString("HH:mm");
            return Redirect($"/portal/book?type={model.Type}&doctorId={model.DoctorId}&date={model.Start:yyyy-MM-dd}" + (result.Message == AppointmentService.SlotTaken ? "" : $"&time={t}"));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id, string? seen, string? returnUrl)
        {
            _appointmentService.UserId = CurrentUserId;
            var result = await _appointmentService.Transition(new TransitionFormVM
            {
                Id = id,
                To = AppointmentStatus.Cancelled,
                Seen = seen ?? string.Empty,
                Reason = "Patient request (portal)"
            }, new ActorScope(false, null, _shell.PatientId), DateTime.Now);
            if (result.Success) this.Success("Your appointment is cancelled.");
            else this.Danger(result.Data is BlockedTransitionVM b ? b.Message : result.Message ?? MessageString.ServerError);
            return Redirect(returnUrl == "/portal/visits" ? returnUrl : "/portal/home");
        }
    }
}
