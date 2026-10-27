using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Totem.IntegrationTests.Infrastructure;

namespace Totem.IntegrationTests.Api;

/// <summary>
/// O refresh chega sem JWT valido; o token anti-CSRF do navegador fica preso ao usuario e sempre falharia.
/// Responder 401 (faltam os dados do refresh) prova que a requisicao passou do filtro anti-CSRF.
/// </summary>
public class RefreshTokenRoutesTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public RefreshTokenRoutesTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Testing");
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, TestClientIpStartupFilter>());
        });
    }

    private HttpClient CreateClient(string ip)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.HeaderName, ip);
        return client;
    }

    [Fact(DisplayName = "Refresh do web sem cabeçalho anti-CSRF passa pelo filtro (antes era 400 e o web deslogava a cada hora)")]
    public async Task WebRefresh_WithoutAntiforgeryHeader_ReachesController()
    {
        var response = await CreateClient("10.0.0.221").PostAsync("/api/totem/RefreshToken/refresh", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
