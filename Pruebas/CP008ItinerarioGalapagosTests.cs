using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Services;
using Xunit;

public sealed class CP008ItinerarioGalapagosTests : CPTestSupport, IClassFixture<AerolineaWebFactory>
{
    public CP008ItinerarioGalapagosTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-008")]
    [Trait("Priority", "Critical")]
    public async Task ItinerarioGalapagos_MuestraCuatroTramosEnOrden()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AerolineaMongoContext>();
        var now = DateTime.UtcNow;
        var itineraries = await db.Itinerarios.Find(i => i.estado == "ACTIVO" && i.tramos.Count == 4).ToListAsync();
        var flights = await db.Vuelos.Find(v => v.fechaOperacion >= DateTime.SpecifyKind(now.Date, DateTimeKind.Utc)
            && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO")).ToListAsync();
        var byId = flights.ToDictionary(v => v._id);
        var selected = itineraries
            .Select(i => (itinerary: i, legs: i.tramos.OrderBy(t => t.orden).ToList()))
            .FirstOrDefault(x => x.legs.All(t => byId.ContainsKey(t.vueloId))
                && x.legs.Select(t => byId[t.vueloId]).All(v => ServicioReservas.SalidaUtc(v) > now));

        Assert.NotNull(selected.itinerary);
        var orderedFlights = selected.legs.Select(t => byId[t.vueloId]).ToList();
        using var client = Factory.CreateClient();
        var response = await client.GetAsync("/Vuelos/Itinerario/" + selected.itinerary._id);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(4, orderedFlights.Count);
        var previousIndex = -1;
        foreach (var flight in orderedFlights)
        {
            var leg = flight.OrigenTexto + " → " + flight.DestinoTexto;
            var currentIndex = html.IndexOf(leg, StringComparison.Ordinal);
            Assert.True(currentIndex > previousIndex, "Los cuatro tramos deben mostrarse en el orden programado.");
            previousIndex = currentIndex;
        }
    }
}
