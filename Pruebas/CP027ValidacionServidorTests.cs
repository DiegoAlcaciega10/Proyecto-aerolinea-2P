using System.Net;

public sealed class CP027ValidacionServidorTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP027ValidacionServidorTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-027")]
    [Trait("Priority", "Critical")]
    public async Task PagoConDatosInvalidos_ElServidorLoRechaza()
    {
        var (scope, db, users) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db);
        var titular = await CrearUsuarioTemporalAsync(users, "cp027");
        try
        {
            var reserva = await ReservarAsync(db, e, titular.Id, 6, "CP027");
            using var client = await ClienteAutenticadoAsync(titular.UserName!, titular.Password);
            var form = await AbrirPagoAsync(client, reserva._id);

            // Se envía directo al servidor, sin la validación del navegador
            var response = await EnviarPagoAsync(client, reserva._id, form,
                tarjeta: "4111111111111112", vencimiento: "01/20", cvv: "12", titular: "123");
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("El número de tarjeta no es válido.", html);
            Assert.Contains("La tarjeta está vencida.", html);
            Assert.Contains("El nombre del titular solo admite letras y espacios.", html);
            Assert.Contains("El código de seguridad debe tener 3 o 4 dígitos.", html);
            Assert.Empty((await db.Compras.Find(c => c._id == form.CompraId).FirstAsync()).pagos);
            Assert.Equal("PENDIENTE", (await db.Reservas.Find(r => r._id == reserva._id).FirstAsync()).estado);
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
            await EliminarUsuarioTemporalAsync(users, titular);
        }
    }

    [Fact]
    [Trait("Case", "CP-027")]
    [Trait("Priority", "Critical")]
    public async Task VueloConDatosInvalidos_ElServidorLoRechaza()
    {
        var (scope, db, _) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioAsync(db, 4);
        try
        {
            using var client = await ClienteAutenticadoAsync("admin01", "Admin123");
            // Fecha que no cae en el día de la frecuencia y aeronave con un identificador inválido
            var html = WebUtility.HtmlDecode(await PostCrearVueloAsync(client, e.Ruta.frecuencias[0].idSql,
                e.Vuelo.fechaOperacion.AddDays(1), "no-es-un-id"));

            Assert.Contains("pero esta frecuencia opera", html);
            Assert.Contains("Seleccione una aeronave válida.", html);
            Assert.Equal(1, await db.Vuelos.CountDocumentsAsync(v => v.ruta.rutaId == e.Ruta._id));
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
        }
    }
}
