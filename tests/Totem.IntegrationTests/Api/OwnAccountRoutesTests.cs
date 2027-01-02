using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using System.Text.Json;
using Totem.IntegrationTests.Infrastructure;

namespace Totem.IntegrationTests.Api;

/// <summary>
/// Acoes sobre a propria conta tiram o id do token. As rotas antigas recebiam o id pela URL,
/// e qualquer usuario autenticado agia sobre a conta de outro.
/// </summary>
public class OwnAccountRoutesTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public OwnAccountRoutesTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Testing");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IStartupFilter, TestClientIpStartupFilter>();
                TestAuthHandler.Register(services);
            });
        });
    }

    private HttpClient CreateClient(string ip, string role)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.HeaderName, ip);
        client.DefaultRequestHeaders.Add("X-Client-Type", "mobile");
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, role);
        return client;
    }

    [Fact(DisplayName = "Logout com id na rota não existe mais (derrubava a sessão de qualquer um)")]
    public async Task Logout_WithUserIdInRoute_ShouldReturn404()
    {
        var response = await CreateClient("10.0.0.211", "System").PostAsync($"/api/totem/identity/logout/{Guid.NewGuid()}", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact(DisplayName = "Troca de senha com id na rota não existe mais (trocava a senha de outra conta)")]
    public async Task ChangePassword_WithUserIdInRoute_ShouldReturn404()
    {
        var response = await CreateClient("10.0.0.212", "User").PostAsync(
            $"/api/totem/identity/user/{Guid.NewGuid()}/change-password", Json(new { }));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact(DisplayName = "Troca de senha da própria conta valida a entrada antes de tocar no banco")]
    public async Task ChangePassword_OwnAccount_WithEmptyBody_ShouldReturn400()
    {
        var response = await CreateClient("10.0.0.213", "User").PostAsync("/api/totem/identity/user/change-password", Json(new { }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            new[] { "O campo Senha Atual é obrigatório.", "O campo Nova Senha é obrigatório." },
            body.RootElement.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
    }

    private static StringContent Json(object value) =>
        new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");
}
