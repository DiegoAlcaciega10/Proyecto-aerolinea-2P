using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

public sealed class CP002InicioSesionTests : IClassFixture<AerolineaWebFactory>
{
    private readonly AerolineaWebFactory _factory;

    public CP002InicioSesionTests(AerolineaWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    [Trait("Case", "CP-002")]
    [Trait("Priority", "Critical")]
    public async Task InicioSesionValido_AccedeAAreaAutorizada()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var loginPage = await client.GetAsync("/Identity/Account/Login");
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);

        var html = await loginPage.Content.ReadAsStringAsync();
        var input = Regex.Match(
            html,
            @"<input\b(?=[^>]*name=""__RequestVerificationToken"")[^>]*>",
            RegexOptions.IgnoreCase);

        Assert.True(input.Success, "El formulario no contiene el token antifalsificación.");

        var token = Regex.Match(input.Value, @"\bvalue=""([^""]+)""", RegexOptions.IgnoreCase)
            .Groups[1].Value;

        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token),
            ["Input.Usuario"] = "cliente01",
            ["Input.Password"] = "Cliente123",
            ["Input.RememberMe"] = "false"
        };

        var loginResponse = await client.PostAsync(
            "/Identity/Account/Login",
            new FormUrlEncodedContent(form));

        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);

        var authorizedPage = await client.GetAsync("/Comprobantes/Index");
        Assert.Equal(HttpStatusCode.OK, authorizedPage.StatusCode);

        var authorizedHtml = await authorizedPage.Content.ReadAsStringAsync();
        Assert.Contains("Comprobantes", authorizedHtml);
    }
}