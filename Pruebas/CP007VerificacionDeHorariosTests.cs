using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Services;
using Xunit;

public sealed class CP007VerificacionDeHorariosTests : CPTestSupport, IClassFixture<AerolineaWebFactory>
{
    public CP007VerificacionDeHorariosTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-007")]
    [Trait("Priority", "High")]
    public async Task Disponibilidad_MuestraHorarioYSentidoDelVuelo()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AerolineaMongoContext>();
        var service = scope.ServiceProvider.GetRequiredService<ServicioReservas>();
        var flight = await VueloFuturoDisponibleAsync(db, service);

        using var client = Factory.CreateClient();
        var response = await client.GetAsync("/Vuelos/Disponibilidad/" + flight._id);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(flight.ruta.origen.codigoIATA + " → " + flight.ruta.destino.codigoIATA, html);
        Assert.Contains(flight.frecuencia.horaSalida[..5] + " - " + flight.frecuencia.horaLlegada[..5], html);
    }
}
