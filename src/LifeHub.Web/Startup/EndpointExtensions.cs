using Microsoft.AspNetCore.Identity;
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

        return endpoints;
    }

}
