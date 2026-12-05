using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using MoldeMVC_Core.Models;
using Xunit;

public sealed class CP001RegistroTests : IClassFixture<AerolineaWebFactory>
{
    private readonly AerolineaWebFactory _factory;

    public CP001RegistroTests(AerolineaWebFactory factory) => _factory = factory;

    [Fact]
    [Trait("Case", "CP-001")]
    [Trait("Priority", "High")]
    public async Task RegistroValido_CreaCuentaConRolPasajero()
    {
        var email = $"cp001-{Guid.NewGuid():N}@example.com";
        var username = $"cp001_{Guid.NewGuid():N}";

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var page = await client.GetAsync("/Identity/Account/Register");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        var html = await page.Content.ReadAsStringAsync();
        var input = Regex.Match(
            html,
            @"<input\b(?=[^>]*name=""__RequestVerificationToken"")[^>]*>",
            RegexOptions.IgnoreCase);
        Assert.True(input.Success, "El formulario no contiene el token antifalsificación.");

        var token = Regex.Match(input.Value, @"\bvalue=""([^""]+)""", RegexOptions.IgnoreCase)
            .Groups[1].Value;
        Assert.False(string.IsNullOrWhiteSpace(token));

        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token),
            ["Input.UserName"] = username,
            ["Input.Nombres"] = "Prueba",
            ["Input.Apellidos"] = "Caso De Prueba",
            ["Input.Email"] = email,
            ["Input.Password"] = "Test12345",
            ["Input.ConfirmPassword"] = "Test12345",
            ["Input.Rol"] = "Pasajero"
        };

        var response = await client.PostAsync(
            "/Identity/Account/Register",
            new FormUrlEncodedContent(form));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser? created = null;

        try
        {
            created = await users.FindByEmailAsync(email);
            Assert.NotNull(created);
            Assert.True(await users.IsInRoleAsync(created!, "Pasajero"));
            Assert.False(await users.IsInRoleAsync(created!, "Administrador"));
        }
        finally
        {
            if (created is not null)
                await users.DeleteAsync(created);
        }
    }
}