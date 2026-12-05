public sealed class CP026IntegridadReferencialTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP026IntegridadReferencialTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-026")]
    [Trait("Priority", "Critical")]
    public async Task ReservaSobreVueloInexistente_SeRechaza()
    {
        var (scope, db, _) = Servicios();
        using var _scope = scope;
        var usuario = NuevoUsuarioId("cp026");
        var pasajero = PasajeroValido("CP026");

        var (reserva, error) = await Reserva.CrearReservaAsync(db, usuario, NuevoObjectId(),
            new List<(Pasajero, int)> { (pasajero, 1) });
        Assert.Null(reserva);
        Assert.Equal("El vuelo seleccionado no existe.", error);

        var (reservaItinerario, errorItinerario) = await Reserva.CrearReservaItinerarioAsync(db, usuario, NuevoObjectId(),
            new List<(Pasajero, Dictionary<string, int>)> { (pasajero, new Dictionary<string, int>()) });
        Assert.Null(reservaItinerario);
        Assert.Equal("El itinerario seleccionado no existe.", errorItinerario);

        // No queda ningún registro huérfano
        Assert.False(await db.Reservas.Find(r => r.usuarioId == usuario).AnyAsync());
        Assert.False(await db.Pasajeros.Find(p => p.numeroDocumento == pasajero.numeroDocumento).AnyAsync());
    }
}
