using System.Net.Http.Headers;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Trips;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace CommuteGuardian.Tests;

/// <summary>Runs the server with an in-memory database and without calling any real service.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    // A shared in-memory database lasts only while a connection to it is open.
    private readonly SqliteConnection _keepAlive = new($"Data Source=file:{Guid.NewGuid()}?mode=memory&cache=shared");

    /// <summary>Answers requests to Transitous.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> Transitous { get; set; } =
        _ => throw new InvalidOperationException("This test doesn't expect a trip search.");

    public HttpClient CreateDevice(string? secret)
    {
        var client = CreateClient();
        if (secret is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _keepAlive.Open();
        builder.UseSetting("ConnectionStrings:Database", _keepAlive.ConnectionString);
        builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(service => service.ImplementationType == typeof(AlertPollingService)));
            services.AddHttpClient<TransitousClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new Handler(request => Transitous(request)));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keepAlive.Dispose();
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
