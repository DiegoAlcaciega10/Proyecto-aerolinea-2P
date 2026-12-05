using System.Net;
using System.Net.Http;

public sealed class CP021CheckInNoAutorizadoTests : CPEscenarioSupport, IClassFixture<AerolineaWebFactory>
{
    public CP021CheckInNoAutorizadoTests(AerolineaWebFactory factory) : base(factory) { }

    private static async Task<HttpResponseMessage> PostCheckInAsync(HttpClient client, string asignacionId)
    {
        var page = await client.GetAsync("/CheckIn");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = TokenAntifalsificacion(await page.Content.ReadAsStringAsync()),
            ["asignacionId"] = asignacionId
        };
        return await client.PostAsync("/CheckIn/Confirmar", new FormUrlEncodedContent(form));
    }

    [Fact]
    [Trait("Case", "CP-021")]
    [Trait("Priority", "Critical")]
    public async Task CheckInDeReservaAjena_SeDeniega()
    {
        var (scope, db, users) = Servicios();
        using var _scope = scope;
        var e = await CrearEscenarioCheckInAbiertoAsync(db);
        var titular = await CrearUsuarioTemporalAsync(users, "cp021");
        try
        {
            // Reserva pagada del titular, con la ventana de check-in abierta
            var reserva = await ReservarAsync(db, e, titular.Id, 1, "CP021");
            await db.Reservas.UpdateOneAsync(r => r._id == reserva._id,
                Builders<Reserva>.Update.Set(r => r.estado, "CONFIRMADA").Set(r => r.fechaExpiracion, null));
            await db.Asignaciones.UpdateManyAsync(a => a.reservaId == reserva._id,
                Builders<Asignacion>.Update.Set(a => a.estado, "CONFIRMADA"));
            var asignacion = await db.Asignaciones.Find(a => a.reservaId == reserva._id).FirstAsync();
            var reservaDb = await db.Reservas.Find(r => r._id == reserva._id).FirstAsync();
            Assert.True(asignacion.EvaluarElegibilidadCheckIn(reservaDb, e.Vuelo, DateTime.UtcNow, 24, 60).Elegible);

            // Otro cliente intenta completar el check-in
            using (var ajeno = await ClienteAutenticadoAsync("cliente01", "Cliente123"))
            {
                var response = await PostCheckInAsync(ajeno, asignacion._id);
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            }
            Assert.Null((await db.Asignaciones.Find(a => a._id == asignacion._id).FirstAsync()).checkIn);

            // Control: el titular sí puede hacerlo (la denegación fue por no ser suya)
            using var propio = await ClienteAutenticadoAsync(titular.UserName!, titular.Password);
            await PostCheckInAsync(propio, asignacion._id);
            Assert.Equal("COMPLETADO", (await db.Asignaciones.Find(a => a._id == asignacion._id).FirstAsync()).checkIn?.estado);
        }
        finally
        {
            await LimpiarEscenarioAsync(db, e);
            await EliminarUsuarioTemporalAsync(users, titular);
        }
    }

    [Fact]
    [Trait("Case", "CP-021")]
    [Trait("Priority", "Critical")]
    public void CheckInDeReservaNoElegible_SeDeniega()
    {
        var vuelo = VueloDePrueba(DateTime.UtcNow.Date.AddDays(1), "10:00:00", "11:00:00", 7);
        var ahora = vuelo.SalidaProgramadaUtc.AddHours(-3);
        var asignacion = new Asignacion { estado = "PENDIENTE", vueloId = vuelo._id };
        var pendiente = new Reserva { estado = "PENDIENTE" };

        Assert.False(asignacion.EvaluarElegibilidadCheckIn(pendiente, vuelo, ahora, 24, 60).Elegible);

        var confirmada = new Reserva { estado = "CONFIRMADA" };
        asignacion.estado = "CONFIRMADA";
        Assert.False(asignacion.EvaluarElegibilidadCheckIn(confirmada, vuelo, vuelo.SalidaProgramadaUtc.AddMinutes(-30), 24, 60).Elegible);
        Assert.False(asignacion.EvaluarElegibilidadCheckIn(confirmada, vuelo, vuelo.SalidaProgramadaUtc.AddHours(1), 24, 60).Elegible);
    }
}
