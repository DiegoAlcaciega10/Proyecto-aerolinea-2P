public sealed class CP012AsientoOcupadoTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP012AsientoOcupadoTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-012")]
    [Trait("Priority", "Critical")]
    public async Task ReservarAsientoYaOcupado_SegundaAsignacionSeRechaza()
    {
        var (scope, db, _) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db);
        try
        {
            await ReservarAsync(db, e, NuevoUsuarioId("cp012a"), 3, "CP012A");

            var (segunda, error) = await Reserva.CrearReservaAsync(db, NuevoUsuarioId("cp012b"), e.Vuelo._id,
                new List<(Pasajero, int)> { (PasajeroDe(e, "CP012B"), 3) });

            Assert.Null(segunda);
            Assert.Equal(Reserva.MensajeAsientoNoDisponible, error);

            // Respaldo en la base: el índice único rechaza otro registro activo del mismo asiento
            var duplicada = AsignacionSemilla(NuevoObjectId(), e.Vuelo._id, 3);
            var ex = await Assert.ThrowsAsync<MongoWriteException>(() => db.Asignaciones.InsertOneAsync(duplicada));
            Assert.Equal(ServerErrorCategory.DuplicateKey, ex.WriteError.Category);
            Assert.Equal(1, await db.Asignaciones.CountDocumentsAsync(a => a.vueloId == e.Vuelo._id && a.numeroAsiento == 3));
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
        }
    }
}
