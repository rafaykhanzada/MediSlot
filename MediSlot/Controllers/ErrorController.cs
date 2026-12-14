using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MediSlot.Controllers
{
    /// <summary>
    /// Target of UseExceptionHandler and UseStatusCodePagesWithReExecute ("/Error/NotFound") — G10.
    /// </summary>
    [AllowAnonymous]
    public class ErrorController(ILogger<ErrorController> logger) : Controller
    {
        private readonly ILogger<ErrorController> _logger = logger;

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult NotFound(int? statusCode = null)
        {
            var exception = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            if (exception != null)
            {
                _logger.LogError(exception.Error, "Unhandled exception on {Path}", exception.Path);
                statusCode = StatusCodes.Status500InternalServerError;
            }

            var code = statusCode ?? StatusCodes.Status404NotFound;
            Response.StatusCode = code;
            ViewBag.StatusCode = code;
            ViewBag.Title = code switch
            {
                404 => "Page not found",
                403 => "Access denied",
                500 => "Something went wrong",
                _ => "Error"
            };
            ViewBag.Detail = code switch
            {
                404 => "The page you are looking for doesn't exist or has been moved.",
                403 => "You don't have permission to view this page.",
                500 => "An unexpected error occurred. Please try again or contact the administrator.",
                _ => "The request could not be completed."
            };
            // A failed page load can simply be tried again; a failed form post is not re-sent from here.
            if (exception != null && HttpMethods.IsGet(Request.Method))
            {
                ViewBag.RetryUrl = exception.Path + Request.QueryString;
            }
            return View();
        }
    }
}
