using System.Net.Http.Headers;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Go;
using CommuteGuardian.Api.Notifications;
using CommuteGuardian.Api.Trips;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommuteGuardian.Tests;

/// <summary>Runs the server with an in-memory database and without calling any real service.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    // A shared in-memory database lasts only while a connection to it is open.
    private readonly SqliteConnection _keepAlive = new($"Data Source=file:{Guid.NewGuid()}?mode=memory&cache=shared");

    /// <summary>Answers requests to Transitous.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> Transitous { get; set; } =
        _ => throw new InvalidOperationException("This test doesn't expect a trip search.");

    /// <summary>Answers requests to Expo.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> Expo { get; set; } =
        _ => throw new InvalidOperationException("This test doesn't expect a notification.");

    /// <summary>Answers requests for live TTC times.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> LiveTrips { get; set; } =
        _ => throw new InvalidOperationException("This test doesn't expect live times to be read.");

    /// <summary>Answers requests to GO. Unless this is set, the server has no key for GO.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage>? Go { get; set; }

    /// <summary>Set before the first request to run at another time.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;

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
        // Also keeps a key on the developer's own computer out of the tests.
        builder.UseSetting("GoTransit:ApiKey", Go is null ? "" : "test-key");
        builder.UseSetting("Demo:Second", "00:00:00.0005");
        builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(service => service.ImplementationType == typeof(AlertPollingService)));
            services.AddHttpClient<TransitousClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new Handler(request => Transitous(request)));
            services.AddHttpClient(LiveTripFeed.ClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new Handler(request => LiveTrips(request)));
            services.AddHttpClient(GoClient.ClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new Handler(request => Go!(request)));
            services.AddHttpClient<ExpoPushClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new Handler(request => Expo(request)));
            services.Replace(ServiceDescriptor.Singleton(Clock));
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
