using LifeHub.Infrastructure;
using LifeHub.Web.Components;
using LifeHub.Web.Startup;

var builder = WebApplication.CreateBuilder(args);

// Local overrides that never get committed (see appsettings.Example.json).
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
// Docker secrets: each file in /run/secrets is a key, "__" separates sections (e.g. Discogs__Token).
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);

builder.Services.AddLifeHubInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddLifeHubSecurity(builder.Environment);
builder.Services.AddLifeHubRateLimiting();
builder.Services.AddLifeHubUi();

var app = builder.Build();

await app.InitializeLifeHubAsync();

app.UseForwardedHeaders();
app.UseLifeHubSecurityHeaders(app.Environment.IsDevelopment());
// After forwarded headers, so limits apply to the real client address.
app.UseRateLimiter();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
// Pages only: re-executing an API POST as the not-found page fails its antiforgery check, so a
// Shortcut with a bad token would get 400 instead of 401. The API answers with plain status codes.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase),
    pages => pages.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Fonts, CSS and JS are public so the sign-in page can render; covers and photos are not
// static files at all (they are served by an authorized endpoint).
app.MapStaticAssets().AllowAnonymous();
app.MapLifeHubEndpoints();
app.MapLifeHubApi();
app.MapRazorComponents<App>()
    // Blazor's own "frame-ancestors 'self'" header would block the full policy set by
    // UseLifeHubSecurityHeaders, which already forbids framing ('none').
    .AddInteractiveServerRenderMode(o => o.ContentSecurityFrameAncestorsPolicy = null);

await app.RunAsync();

/// <summary>Exposed for integration tests.</summary>
public partial class Program;
