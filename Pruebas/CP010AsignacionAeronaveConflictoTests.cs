public sealed class CP010AsignacionAeronaveConflictoTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP010AsignacionAeronaveConflictoTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-010")]
    [Trait("Priority", "Critical")]
    public async Task AsignarAeronaveConCruceHorario_SeRechaza()
    {
        var (scope, db, _) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db, 4, "09:00:00", "10:00:00");
        try
        {
            // Otra frecuencia el mismo día (09:30-10:30) que se cruza con el vuelo que ya usa la aeronave
            var ruta2 = NuevaRuta(e.Ruta, NewSqlId(), e.Ruta.frecuencias[0].diaSemana, "09:30:00", "10:30:00");
            await db.Rutas.InsertOneAsync(ruta2);
            e.RutasExtra.Add(ruta2._id);

            using var client = await ClienteAutenticadoAsync("admin01", "Admin123");
            var html = await PostCrearVueloAsync(client, ruta2.frecuencias[0].idSql, e.Vuelo.fechaOperacion, e.Aeronave._id);

            Assert.Contains("La aeronave " + e.Aeronave.matricula + " ya tiene el vuelo", html);
            Assert.False(await db.Vuelos.Find(v => v.ruta.rutaId == ruta2._id).AnyAsync());
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
        }
    }
}
