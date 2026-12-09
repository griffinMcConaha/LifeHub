using Microsoft.AspNetCore.Identity;
using LifeHub.Core.MediaVault.Storage;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

public static class EndpointExtensions
{
    public static IEndpointRouteBuilder MapLifeHubEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous().ExcludeFromDescription();

        endpoints.MapPost("/account/logout", async ([FromServices] SignInManager<IdentityUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.LocalRedirect("/account/login");
        });

        // Covers and photos come from our own storage, behind sign-in like everything else.
        endpoints.MapGet("/media-files/{**path}", (string path, string? size, HttpContext http, [FromServices] IMediaStorage storage) =>
        {
            var file = storage.Open(path, thumbnail: size == "thumb");
            if (file is null) return Results.NotFound();
            // File names are unique per upload, so a cached copy never goes stale. Private: personal data.
            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            // SVG can carry script; sandbox it in case someone opens it directly.
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
            return Results.Stream(file.Value.Content, file.Value.ContentType);
        }).ExcludeFromDescription();

        return endpoints;
    }

}
