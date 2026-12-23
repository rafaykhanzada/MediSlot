using MediSlot.Infrastructure;
using Core.Constants;
using Core.Helper;
using Microsoft.AspNetCore.Authorization;
using Service.IServices;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
new IdentityRegister(builder);

builder.Services.AddDistributedMemoryCache(); // In-memory session cache
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});
builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

// Auth decision (checklist §6): every endpoint requires a signed-in user unless it opts out with [AllowAnonymous].
// Avoids G12 (anonymous request reaching User.Claims...!).
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

new DependencyRegister(builder);

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error/NotFound");   // handled by ErrorController.NotFound (G10)
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles(new StaticFileOptions
{
    // PWA: the service worker and the offline page must never be served stale, or app updates would not reach installs.
    OnPrepareResponse = ctx =>
    {
        var path = ctx.Context.Request.Path.Value;
        if (path is "/sw.js" or "/offline.html" || (path?.EndsWith(".webmanifest") ?? false))
            ctx.Context.Response.Headers.CacheControl = "no-cache";
    }
});
app.UseStatusCodePagesWithReExecute("/Error/NotFound", "?statusCode={0}");

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

RoutingRegister Routing = new RoutingRegister();
Routing.RegisterRoutes(app);
// ⚠️ G11: middleware added after this line only sees requests no endpoint matched.

ServiceActivator.Configure(app.Services);
SiteUrl.FilePath = app.Environment.ContentRootPath;   // SiteUrl lives in StringConstant.cs

// Seed roles + default admin user (logs a warning and continues if the DB isn't migrated yet).
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<ISeedService>().SeedAsync();
    // Sample data for every screen — local development only.
    if (app.Environment.IsDevelopment())
        await scope.ServiceProvider.GetRequiredService<IDemoDataSeeder>().SeedAsync();
}

app.Run();

// Lets MediSlot.Tests start the app in memory (WebApplicationFactory<Program>).
public partial class Program { }
