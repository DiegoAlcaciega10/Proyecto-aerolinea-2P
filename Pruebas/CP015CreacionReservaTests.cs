public sealed class CP015CreacionReservaTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP015CreacionReservaTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-015")]
    [Trait("Priority", "Critical")]
    public async Task ConfirmarReserva_RegistraReservaIdentificablePendiente()
    {
        var (scope, db, _) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db);
        try
        {
            var usuario = NuevoUsuarioId("cp015");
            var antes = DateTime.UtcNow;
            var (reserva, error) = await Reserva.CrearReservaAsync(db, usuario, e.Vuelo._id,
                new List<(Pasajero, int)> { (PasajeroDe(e, "CP015"), 5) });

            Assert.Null(error);
            Assert.NotNull(reserva);
            var guardada = await db.Reservas.Find(r => r._id == reserva!._id).FirstOrDefaultAsync();
            Assert.NotNull(guardada);
            Assert.Matches(@"^RV\d{8,}$", guardada.codigoReserva);
            Assert.Equal("PENDIENTE", guardada.estado);
            Assert.Equal(usuario, guardada.usuarioId);
            Assert.NotNull(guardada.fechaExpiracion);
            Assert.True(guardada.fechaExpiracion <= antes.AddMinutes(Reserva.MinutosRetencion + 1));

            var asignacion = Assert.Single(await db.Asignaciones.Find(a => a.reservaId == guardada._id).ToListAsync());
            Assert.Equal(e.Vuelo._id, asignacion.vueloId);
            Assert.Equal(5, asignacion.numeroAsiento);
            Assert.Equal("PENDIENTE", asignacion.estado);
            Assert.Equal(6, await e.Vuelo.DisponiblesAsync(db));
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
        }
    }
}
