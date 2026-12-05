using System.Net;

public sealed class CP028SolicitudRepetidaTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP028SolicitudRepetidaTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-028")]
    [Trait("Priority", "Critical")]
    public async Task PagoRepetido_NoGeneraUnSegundoCobro()
    {
        var (scope, db, users) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db);
        var titular = await CrearUsuarioTemporalAsync(users, "cp028");
        try
        {
            var reserva = await ReservarAsync(db, e, titular.Id, 7, "CP028");
            using var client = await ClienteAutenticadoAsync(titular.UserName!, titular.Password);
            var form = await AbrirPagoAsync(client, reserva._id);

            // Doble clic: dos envíos simultáneos del mismo formulario, y luego un reenvío
            var simultaneos = await Task.WhenAll(
                EnviarPagoAsync(client, reserva._id, form, TarjetaAprobada),
                EnviarPagoAsync(client, reserva._id, form, TarjetaAprobada));
            var repetido = await EnviarPagoAsync(client, reserva._id, form, TarjetaAprobada);

            Assert.All(simultaneos.Append(repetido), r => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode));
            var compras = await db.Compras.Find(c => c.reservaId == reserva._id && c.estado != "ANULADA").ToListAsync();
            var compra = Assert.Single(compras);
            Assert.Equal("PAGADA", compra.estado);
            Assert.Single(compra.pagos, p => p.estado == "APROBADO");
            Assert.Equal(2, compra.comprobantes.Count);
            Assert.Equal("CONFIRMADA", (await db.Reservas.Find(r => r._id == reserva._id).FirstAsync()).estado);
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
            await EliminarUsuarioTemporalAsync(users, titular);
        }
    }
}
