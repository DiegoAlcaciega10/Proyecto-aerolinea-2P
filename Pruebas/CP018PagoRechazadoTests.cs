using System.Net;

public sealed class CP018PagoRechazadoTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP018PagoRechazadoTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-018")]
    [Trait("Priority", "Critical")]
    public async Task PagoRechazado_LaCompraNoSePresentaComoPagada()
    {
        var (scope, db, users) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db);
        var titular = await CrearUsuarioTemporalAsync(users, "cp018");
        try
        {
            var reserva = await ReservarAsync(db, e, titular.Id, 4, "CP018");
            using var client = await ClienteAutenticadoAsync(titular.UserName!, titular.Password);
            var form = await AbrirPagoAsync(client, reserva._id);

            var response = await EnviarPagoAsync(client, reserva._id, form, TarjetaRechazada());

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            var compra = await db.Compras.Find(c => c._id == form.CompraId).FirstAsync();
            Assert.Equal("PENDIENTE", compra.estado);
            Assert.False(compra.YaPagada);
            Assert.Equal("RECHAZADO", Assert.Single(compra.pagos).estado);
            Assert.Empty(compra.comprobantes);

            Assert.Equal("PENDIENTE", (await db.Reservas.Find(r => r._id == reserva._id).FirstAsync()).estado);
            Assert.All(await db.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync(),
                a => Assert.Equal("PENDIENTE", a.estado));
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
            await EliminarUsuarioTemporalAsync(users, titular);
        }
    }
}
