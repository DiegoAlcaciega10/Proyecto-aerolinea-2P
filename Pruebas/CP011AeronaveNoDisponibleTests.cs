using System.Net;

public sealed class CP011AeronaveNoDisponibleTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP011AeronaveNoDisponibleTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-011")]
    [Trait("Priority", "Critical")]
    public async Task AsignarAeronaveNoDisponible_NoSeAcepta()
    {
        var (scope, db, _) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db, 4);
        try
        {
            var noDisponible = NuevaAeronave("NO_DISPONIBLE");
            await db.Aeronaves.InsertOneAsync(noDisponible);
            e.AeronavesExtra.Add(noDisponible._id);

            // Misma frecuencia una semana después: solo falla por el estado de la aeronave
            using var client = await ClienteAutenticadoAsync("admin01", "Admin123");
            var html = WebUtility.HtmlDecode(await PostCrearVueloAsync(client, e.Ruta.frecuencias[0].idSql,
                e.Vuelo.fechaOperacion.AddDays(7), noDisponible._id));

            Assert.Contains("La aeronave seleccionada no está disponible.", html);
            Assert.False(await db.Vuelos.Find(v => v.aeronave != null && v.aeronave.aeronaveId == noDisponible._id).AnyAsync());
            // Regla del modelo: una aeronave no disponible tampoco habilita reservas
            Assert.NotNull(e.Vuelo.MotivoDisponibilidadOperativa(true, true, "NO_DISPONIBLE"));
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
        }
    }
}
