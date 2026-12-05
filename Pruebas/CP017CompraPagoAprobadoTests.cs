using System.Net;
using MongoDB.Bson;

public sealed class CP017CompraPagoAprobadoTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP017CompraPagoAprobadoTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-017")]
    [Trait("Priority", "Critical")]
    public async Task PagoAprobado_CompraPagadaReservaYAsientosConfirmados()
    {
        var (scope, db, users) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db);
        var titular = await CrearUsuarioTemporalAsync(users, "cp017");
        try
        {
            var reserva = await ReservarAsync(db, e, titular.Id, 2, "CP017");
            using var client = await ClienteAutenticadoAsync(titular.UserName!, titular.Password);
            var form = await AbrirPagoAsync(client, reserva._id);

            var response = await EnviarPagoAsync(client, reserva._id, form, TarjetaAprobada);

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("Confirmacion", response.Headers.Location?.OriginalString ?? "");

            var compra = await db.Compras.Find(c => c._id == form.CompraId).FirstAsync();
            Assert.Equal("PAGADA", compra.estado);
            var pago = Assert.Single(compra.pagos);
            Assert.Equal("APROBADO", pago.estado);
            Assert.Equal("1111", pago.ultimosCuatroDigitos);
            Assert.Equal(compra.importe, pago.importe);
            Assert.Equal(new[] { "CONFIRMACION", "FACTURA" }, compra.comprobantes.Select(c => c.tipo).OrderBy(t => t));

            var reservaDb = await db.Reservas.Find(r => r._id == reserva._id).FirstAsync();
            Assert.Equal("CONFIRMADA", reservaDb.estado);
            Assert.Null(reservaDb.fechaExpiracion);
            Assert.All(await db.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync(),
                a => Assert.Equal("CONFIRMADA", a.estado));

            // RNF-018: no se guarda el número completo de la tarjeta ni el CVV
            var raw = await db.Compras.Database.GetCollection<BsonDocument>("compras")
                .Find(Builders<BsonDocument>.Filter.Eq("_id", ObjectId.Parse(form.CompraId))).FirstAsync();
            Assert.DoesNotContain(TarjetaAprobada, raw.ToJson());
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
            await EliminarUsuarioTemporalAsync(users, titular);
        }
    }
}
