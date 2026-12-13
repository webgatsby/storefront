using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace Storefront.EndToEnd.Tests;

/// <summary>Starts the whole system (containers, Keycloak, all services) once for the test run.</summary>
public sealed class StorefrontAppFixture : IAsyncLifetime
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(5);
    private static readonly string[] Services = ["catalog-api", "basket-api", "ordering-api", "inventory-api", "payment-api", "notification-api", "gateway"];

    private DistributedApplication? _app;

    public DistributedApplication App => _app ?? throw new InvalidOperationException("Not started.");

    public async ValueTask InitializeAsync()
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Storefront_AppHost>();
        _app = await builder.BuildAsync().WaitAsync(StartupTimeout);
        await _app.StartAsync().WaitAsync(StartupTimeout);

        foreach (var service in Services)
        {
            await _app.ResourceNotifications.WaitForResourceHealthyAsync(service).WaitAsync(StartupTimeout);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    public HttpClient Gateway() => App.CreateHttpClient("gateway");

    public async Task<HttpClient> GatewayAsAsync(string username, CancellationToken cancellationToken)
    {
        // Keycloak serves the local development certificate; this client only ever talks to that container.
        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator };
        using var keycloak = new HttpClient(handler) { BaseAddress = App.GetEndpoint("keycloak", "http") };

        using var response = await keycloak.PostAsync(
            "/realms/storefront/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "storefront-public",
                ["username"] = username,
                ["password"] = username,
            }),
            cancellationToken);
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);

        var client = Gateway();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        return client;
    }

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string AccessToken);
}
