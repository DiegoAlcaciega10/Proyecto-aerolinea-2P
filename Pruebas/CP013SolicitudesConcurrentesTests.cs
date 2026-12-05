public sealed class CP013SolicitudesConcurrentesTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP013SolicitudesConcurrentesTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-013")]
    [Trait("Priority", "Critical")]
    public async Task DosClientesSimultaneos_SoloUnoObtieneElUltimoAsiento()
    {
        var (scope, db, _) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db);
        try
        {
            // Se ocupan 6 de los 7 asientos: queda libre solo el 7
            var semilla = ReservaSemilla("cp013");
            await db.Reservas.InsertOneAsync(semilla);
            await db.Asignaciones.InsertManyAsync(Enumerable.Range(1, 6).Select(n => AsignacionSemilla(semilla._id, e.Vuelo._id, n)));
            Assert.Equal(1, await e.Vuelo.DisponiblesAsync(db));

            var pasajeros = new[] { PasajeroDe(e, "CP013A"), PasajeroDe(e, "CP013B") };
            var tareas = pasajeros.Select((p, i) => Task.Run(() => Reserva.CrearReservaAsync(db, NuevoUsuarioId("cp013" + i),
                e.Vuelo._id, new List<(Pasajero, int)> { (p, 7) }))).ToArray();
            var resultados = await Task.WhenAll(tareas);

            Assert.Single(resultados, r => r.reserva != null);
            Assert.Single(resultados, r => r.reserva == null && r.error != null);
            Assert.Equal(1, await db.Asignaciones.CountDocumentsAsync(a => a.vueloId == e.Vuelo._id && a.numeroAsiento == 7));
            Assert.Equal(0, await e.Vuelo.DisponiblesAsync(db));
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
        }
    }
}
