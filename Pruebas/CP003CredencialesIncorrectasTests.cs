using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using Xunit;

public sealed class CP003CredencialesIncorrectasTests
    : IClassFixture<AerolineaWebFactory>
{
    private readonly AerolineaWebFactory _factory;

    public CP003CredencialesIncorrectasTests(AerolineaWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    [Trait("Case", "CP-003")]
    [Trait("Priority", "Critical")]
    public async Task CredencialesIncorrectas_DeniegaAccesoSinRevelarDatos()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var id = Guid.NewGuid().ToString();
        var username = $"cp003_{Guid.NewGuid():N}";
        var email = $"cp003-{Guid.NewGuid():N}@example.com";
        const string passwordIncorrecta = "NoEsLaClave123";

        var usuario = new ApplicationUser
        {
            Id = id,
            UserName = username,
            Email = email,
            Nombres = "Prueba",
            Apellidos = "Caso CP",
            EmailConfirmed = true
        };

        var creado = await users.CreateAsync(usuario, "ClaveValida123");
        Assert.True(creado.Succeeded, string.Join(" | ", creado.Errors.Select(e => e.Description)));

        try
        {
            var rol = await users.AddToRoleAsync(usuario, RolesUsuarios.Pasajero);
            Assert.True(rol.Succeeded, string.Join(" | ", rol.Errors.Select(e => e.Description)));

            using var client = _factory.CreateClient(
                new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

            var paginaLogin = await client.GetAsync("/Identity/Account/Login");
            Assert.Equal(HttpStatusCode.OK, paginaLogin.StatusCode);

            var html = await paginaLogin.Content.ReadAsStringAsync();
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
                ["Input.Usuario"] = username,
                ["Input.Password"] = passwordIncorrecta,
                ["Input.RememberMe"] = "false"
            };

            var respuestaLogin = await client.PostAsync(
                "/Identity/Account/Login",
                new FormUrlEncodedContent(form));

            Assert.Equal(HttpStatusCode.OK, respuestaLogin.StatusCode);

            var cuerpo = await respuestaLogin.Content.ReadAsStringAsync();
            var texto = WebUtility.HtmlDecode(Regex.Replace(cuerpo, "<[^>]+>", " "));

            Assert.Contains("Usuario o contraseña incorrectos.", texto);
            Assert.False(cuerpo.Contains(passwordIncorrecta, StringComparison.Ordinal));

            var paginaProtegida = await client.GetAsync("/Comprobantes/Index");
            Assert.Equal(HttpStatusCode.Redirect, paginaProtegida.StatusCode);
            Assert.Contains(
                "/Identity/Account/Login",
                paginaProtegida.Headers.Location?.OriginalString ?? "");
        }
        finally
        {
            var existente = await users.FindByIdAsync(id);
            if (existente is not null)
            {
                await users.DeleteAsync(existente);
            }
        }
    }
}