using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MoldeMVC_Core.Data;
using Xunit;

public sealed class CP006DiaOperacionNoValidoTests : CPTestSupport, IClassFixture<AerolineaWebFactory>
{
    public CP006DiaOperacionNoValidoTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-006")]
    [Trait("Priority", "Critical")]
    public async Task BuscarEnDiaSinOperacion_NoMuestraVueloDeLaRuta()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AerolineaMongoContext>();
        var routes = await db.Rutas.Find(r => r.activa).ToListAsync();
        var route = routes.FirstOrDefault(r => r.frecuencias.Count(f => f.activa) == 1)
            ?? throw new InvalidOperationException("Se necesita una ruta activa con una frecuencia para probar el día no operativo.");
        var frequency = route.frecuencias.Single(f => f.activa);
        var date = DateTime.UtcNow.Date.AddDays(1);
        while (DiaSemana(date) == frequency.diaSemana) date = date.AddDays(1);

        using var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var url = $"/Vuelos/Resultados?origenId={route.origen.aeropuertoId}&destinoId={route.destino.aeropuertoId}&fecha={date:yyyy-MM-dd}&pasajeros=1";
        var response = await client.GetAsync(url);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("No hay vuelos disponibles", html);
        Assert.DoesNotContain("Seleccionar vuelo", html);
    }
}
