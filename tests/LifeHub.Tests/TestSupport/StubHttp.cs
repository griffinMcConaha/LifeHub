using System.Net;
using System.Text;

namespace LifeHub.Tests.TestSupport;

/// <summary>Answers requests from fixture files and records what was asked.</summary>
public sealed class StubHttp : HttpMessageHandler
{
    private readonly List<(Func<Uri, bool> Match, Func<HttpResponseMessage> Respond)> _routes = [];
    public List<HttpRequestMessage> Requests { get; } = [];

    public static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "External", name));

    public StubHttp Json(string pathContains, string fixture, HttpStatusCode status = HttpStatusCode.OK)
    {
        _routes.Add((u => u.PathAndQuery.Contains(pathContains, StringComparison.Ordinal),
            () => new HttpResponseMessage(status) { Content = new StringContent(Fixture(fixture), Encoding.UTF8, "application/json") }));
        return this;
    }

    public StubHttp Respond(Func<Uri, bool> match, Func<HttpResponseMessage> respond)
    {
        _routes.Add((match, respond));
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        foreach (var (match, respond) in _routes)
            if (match(request.RequestUri!)) return Task.FromResult(respond());
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    public HttpClient Client(string baseUrl) => new(this) { BaseAddress = new Uri(baseUrl) };
}
