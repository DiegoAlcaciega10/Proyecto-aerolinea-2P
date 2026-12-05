using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Services;
using Xunit;

public sealed class CP005BusquedaPorRutaYFechaTests : CPTestSupport, IClassFixture<AerolineaWebFactory>
{
    public CP005BusquedaPorRutaYFechaTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-005")]
    [Trait("Priority", "High")]
    public async Task BuscarPorOrigenDestinoYFecha_MuestraVueloCoincidente()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AerolineaMongoContext>();
        var service = scope.ServiceProvider.GetRequiredService<ServicioReservas>();
        var flight = await VueloFuturoDisponibleAsync(db, service);

        using var client = Factory.CreateClient();
        var url = $"/Vuelos/Resultados?origenId={flight.ruta.origen.aeropuertoId}&destinoId={flight.ruta.destino.aeropuertoId}&fecha={flight.fechaOperacion:yyyy-MM-dd}&pasajeros=1";
        var response = await client.GetAsync(url);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(flight.ruta.origen.codigoIATA + " → " + flight.ruta.destino.codigoIATA, html);
        Assert.Contains(flight.frecuencia.horaSalida[..5], html);
    }
}
