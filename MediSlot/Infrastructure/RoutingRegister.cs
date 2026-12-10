namespace MediSlot.Infrastructure
{
     public class RoutingRegister
    {
        // ⚠️ G19: the default route has no {id?} segment — pass ids as query strings (~/X/Edit?id=5).
        public  void RegisterRoutes(WebApplication app)
        {
            app.UseEndpoints(routes =>
            {
                // Documentation: readable URLs (/docs, /docs/guides/appointment-lifecycle, /docs/api), before the default route.
                routes.MapControllerRoute(name: "DocsHome", pattern: "docs", defaults: new { controller = "Docs", action = "Index" });
                routes.MapControllerRoute(name: "DocsGuide", pattern: "docs/guides/{slug}", defaults: new { controller = "Docs", action = "Guide" });
                routes.MapControllerRoute(name: "default", pattern: "{controller=Account}/{action=Login}");
                routes.MapControllerRoute(name: "AdminDashboard", pattern: "admin-dashboard", defaults: new { controller = "Dashboard", action = "Index" });
                routes.MapControllerRoute(name: "Login", pattern: "login", defaults: new { controller = "Account", action = "Login" });
            });
        }
    }
}
