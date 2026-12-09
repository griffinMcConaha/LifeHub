using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Options;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace LifeHub.Web.Startup;

public static class SecurityExtensions
{
    public static IServiceCollection AddLifeHubSecurity(this IServiceCollection services, IWebHostEnvironment environment)
    {
        // Cookies must survive restarts and redeploys: keep the key ring on the storage volume.
        services.AddDataProtection()
            .SetApplicationName("LifeHub")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(ResolveStorage(services), "keys")));

        services.AddCascadingAuthenticationState();
        services.AddAuthentication(o =>
            {
                o.DefaultScheme = IdentityConstants.ApplicationScheme;
                o.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(ApiTokenAuthenticationHandler.SchemeName, null)
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(o =>
        {
            o.LoginPath = "/account/login";
            o.AccessDeniedPath = "/account/login";
            o.Cookie.Name = "lifehub.auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            // Production is HTTPS-only behind Caddy. Local `dotnet run` on http still works.
            o.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            o.ExpireTimeSpan = TimeSpan.FromDays(30);
            o.SlidingExpiration = true;
        });

        services.AddIdentityCore<IdentityUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.SignIn.RequireConfirmedAccount = false;
                o.Password.RequiredLength = 12;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireDigit = false;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<LifeHubDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        // Everything requires sign-in unless it explicitly opts out ([AllowAnonymous]).
        // The one exception is the Blazor framework script (_framework/blazor.web.js): it holds
        // no personal data, the sign-in page needs it, and the framework maps it without a
        // hook for endpoint metadata.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAssertion(ctx => ctx.User.Identity?.IsAuthenticated == true || IsFrameworkScript(ctx.Resource))
                .Build());

        services.Configure<ForwardedHeadersOptions>(o =>
        {
            // The app is only reachable through Caddy on the private compose network.
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        services.AddAntiforgery(o =>
        {
            o.Cookie.Name = "lifehub.af";
            o.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });

        return services;
    }

    internal static bool IsFrameworkScript(object? resource) =>
        resource is HttpContext http && http.Request.Path.StartsWithSegments("/_framework", StringComparison.Ordinal);

    private static string ResolveStorage(IServiceCollection services)
    {
        using var sp = services.BuildServiceProvider();
        return sp.GetRequiredService<IOptions<LifeHubOptions>>().Value.StoragePath;
    }
}
