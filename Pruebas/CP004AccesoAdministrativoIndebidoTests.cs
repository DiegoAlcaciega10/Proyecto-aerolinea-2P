using System.Net;
using Xunit;

public sealed class CP004AccesoAdministrativoIndebidoTests : CPTestSupport, IClassFixture<AerolineaWebFactory>
{
    public CP004AccesoAdministrativoIndebidoTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-004")]
    [Trait("Priority", "Critical")]
    public async Task Cliente_NoPuedeAbrirFuncionAdministrativa()
    {
        using var client = await ClienteAutenticadoAsync("cliente01", "Cliente123");
        var response = await client.GetAsync("/Admin/Index");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("AccessDenied", response.Headers.Location?.OriginalString ?? "");
    }
}
