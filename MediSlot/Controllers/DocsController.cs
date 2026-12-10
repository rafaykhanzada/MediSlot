using MediSlot.Docs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediSlot.Controllers
{
    /// <summary>
    /// Documentation: home with search, guide articles and the API reference (Docs artboards 15–17).
    /// Public, like any product documentation: no sign-in needed.
    /// </summary>
    [AllowAnonymous]
    public class DocsController(IConfiguration configuration, ILogger<DocsController> logger) : Controller
    {
        public IActionResult Index(string? q)
        {
            ViewData["DocsNav"] = "guides";
            return View(new DocsHomeVM
            {
                Query = q?.Trim() ?? string.Empty,
                Results = DocsCatalog.Search(q),
                Support = Support()
            });
        }

        public IActionResult Guide(string? slug)
        {
            var guide = DocsCatalog.Find(slug);
            if (guide == null) return NotFound();
            ViewData["DocsNav"] = "guides";
            ViewData["Title"] = guide.Title;
            return View(new DocsGuideVM
            {
                Guide = guide,
                Previous = DocsCatalog.Previous(guide),
                Next = DocsCatalog.Next(guide),
                Related = guide.Related.Select(DocsCatalog.Find).OfType<DocGuide>().ToList(),
                Support = Support()
            });
        }

        public IActionResult Api()
        {
            ViewData["DocsNav"] = "api";
            ViewData["Title"] = "Create an appointment — API reference";
            return View();
        }

        /// <summary>"Was this page helpful?" — recorded in the log; the page thanks the reader either way.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Feedback(string? slug, bool helpful)
        {
            var guide = DocsCatalog.Find(slug);
            if (guide == null) return NotFound();
            logger.LogInformation("Docs feedback: {Slug} helpful={Helpful}", guide.Slug, helpful);
            if (Request.Headers.XRequestedWith == "XMLHttpRequest") return NoContent();
            TempData["DocsFeedback"] = helpful ? "yes" : "no";
            return Redirect(guide.Url + "#feedback");
        }

        /// <summary>Support links come from configuration ("Docs" section); the buttons are hidden when they aren't set.</summary>
        private DocsSupportVM Support() => new()
        {
            Email = configuration["Docs:SupportEmail"],
            EditUrl = configuration["Docs:EditUrl"]
        };
    }
}
