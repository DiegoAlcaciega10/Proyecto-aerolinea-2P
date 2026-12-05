using System.Globalization;
using System.Net;
using System.Net.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MoldeMVC_Core.Data;

// Datos temporales aislados (ruta, aeronave y vuelo propios) para los casos críticos.
// Todo lo creado se elimina al final de cada prueba, sin tocar los vuelos reales.
public abstract class CPEscenarioSupport : CPTestSupport
{
    protected CPEscenarioSupport(AerolineaWebFactory factory) : base(factory) { }

    protected static DateTime AhoraEcuador => DateTime.UtcNow - Vuelo.DesfaseEcuador;

    protected sealed class Escenario
    {
        public Ruta Ruta { get; init; } = default!;
        public Aeronave Aeronave { get; init; } = default!;
        public Vuelo Vuelo { get; init; } = default!;
        public List<string> RutasExtra { get; } = new();
        public List<string> AeronavesExtra { get; } = new();
        public List<string> Documentos { get; } = new();
    }

    // Vuelo reservable dentro de 'diasAdelante' días (hora local de Ecuador)
    protected static Task<Escenario> CrearEscenarioAsync(AerolineaMongoContext db, int diasAdelante = 3,
        string salida = "10:00:00", string llegada = "11:00:00")
    {
        var fecha = DateTime.SpecifyKind(AhoraEcuador.Date.AddDays(diasAdelante), DateTimeKind.Utc);
        return CrearEscenarioAsync(db, fecha, salida, llegada);
    }

    protected static async Task<Escenario> CrearEscenarioAsync(AerolineaMongoContext db, DateTime fecha, string salida, string llegada)
    {
        var baseRoute = await db.Rutas.Find(r => r.activa).FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("Se necesita al menos una ruta activa en MongoDB.");
        var ruta = NuevaRuta(baseRoute, NewSqlId(), DiaSemana(fecha), salida, llegada);
        var aeronave = NuevaAeronave("DISPONIBLE");
        await db.Rutas.InsertOneAsync(ruta);
        await db.Aeronaves.InsertOneAsync(aeronave);
        var vuelo = NuevoVuelo(ruta, ruta.frecuencias[0], aeronave, fecha);
        await db.Vuelos.InsertOneAsync(vuelo);
        return new Escenario { Ruta = ruta, Aeronave = aeronave, Vuelo = vuelo };
    }

    // Vuelo cuya ventana de check-in (24 h a 60 min antes) está abierta ahora
    protected static Task<Escenario> CrearEscenarioCheckInAbiertoAsync(AerolineaMongoContext db)
    {
        var ahora = AhoraEcuador;
        DateTime salidaLocal = ahora.Hour < 19
            ? ahora.AddHours(3)
            : ahora.Date.AddDays(1).AddHours(3);
        var fecha = DateTime.SpecifyKind(salidaLocal.Date, DateTimeKind.Utc);
        var salida = salidaLocal.TimeOfDay;
        var llegada = salida.Add(TimeSpan.FromHours(1));
        return CrearEscenarioAsync(db, fecha,
            salida.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture),
            llegada.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture));
    }

    protected static Pasajero PasajeroDe(Escenario e, string prefijo)
    {
        var p = PasajeroValido(prefijo);
        e.Documentos.Add(p.numeroDocumento);
        return p;
    }

    protected static async Task LimpiarEscenarioAsync(AerolineaMongoContext db, Escenario e)
    {
        var vuelos = await db.Vuelos.Find(v => v.ruta.rutaId == e.Ruta._id || e.RutasExtra.Contains(v.ruta.rutaId)
            || (v.aeronave != null && (v.aeronave.aeronaveId == e.Aeronave._id || e.AeronavesExtra.Contains(v.aeronave.aeronaveId)))).ToListAsync();
        var vueloIds = vuelos.Select(v => v._id).Append(e.Vuelo._id).Distinct().ToList();
        var reservaIds = (await db.Asignaciones.Find(a => vueloIds.Contains(a.vueloId)).ToListAsync())
            .Select(a => a.reservaId).Distinct().ToList();
        await db.Compras.DeleteManyAsync(c => reservaIds.Contains(c.reservaId));
        await db.Asignaciones.DeleteManyAsync(a => vueloIds.Contains(a.vueloId) || reservaIds.Contains(a.reservaId));
        await db.Reservas.DeleteManyAsync(r => reservaIds.Contains(r._id));
        await db.Vuelos.DeleteManyAsync(v => vueloIds.Contains(v._id));
        if (e.Documentos.Count > 0)
        {
            await db.Pasajeros.DeleteManyAsync(p => e.Documentos.Contains(p.numeroDocumento));
        }
        var rutas = e.RutasExtra.Append(e.Ruta._id).ToList();
        var aeronaves = e.AeronavesExtra.Append(e.Aeronave._id).ToList();
        await db.Rutas.DeleteManyAsync(r => rutas.Contains(r._id));
        await db.Aeronaves.DeleteManyAsync(a => aeronaves.Contains(a._id));
    }

    // Reserva PENDIENTE con 1 pasajero en el asiento indicado (lógica real de Reserva_Logica)
    protected static async Task<Reserva> ReservarAsync(AerolineaMongoContext db, Escenario e, string usuarioId, int asiento, string prefijo)
    {
        var (reserva, error) = await Reserva.CrearReservaAsync(db, usuarioId, e.Vuelo._id,
            new List<(Pasajero, int)> { (PasajeroDe(e, prefijo), asiento) });
        Assert.True(reserva != null, "No se pudo crear la reserva de prueba: " + error);
        return reserva!;
    }

    // ---------------------- Pago simulado por HTTP ----------------------

    protected const string TarjetaAprobada = "4111111111111111";

    // Visa válida por Luhn que termina en 0000 (DP-06: el simulador la rechaza)
    protected static string TarjetaRechazada()
    {
        for (int d = 0; d <= 9; d++)
        {
            var numero = "41111111111" + d + "0000";
            if (ReglasTarjeta.LuhnValido(numero)) return numero;
        }
        throw new InvalidOperationException("No se encontró una tarjeta de rechazo válida.");
    }

    protected static string VencimientoVigente()
    {
        var f = DateTime.UtcNow.AddYears(2);
        return f.ToString("MM", CultureInfo.InvariantCulture) + "/" + f.ToString("yy", CultureInfo.InvariantCulture);
    }

    protected sealed record FormularioPago(string Token, string CompraId, string Clave);

    protected static async Task<FormularioPago> AbrirPagoAsync(HttpClient client, string reservaId)
    {
        var page = await client.GetAsync("/Compras/Pagar?reservaId=" + reservaId);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        return new FormularioPago(TokenAntifalsificacion(html), InputValue(html, "_id"), InputValue(html, "claveIdempotencia"));
    }

    protected static Task<HttpResponseMessage> EnviarPagoAsync(HttpClient client, string reservaId, FormularioPago f,
        string tarjeta, string? vencimiento = null, string cvv = "123", string titular = "PASAJERO PRUEBA")
    {
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = f.Token,
            ["_id"] = f.CompraId,
            ["claveIdempotencia"] = f.Clave,
            ["metodoPagoCodigo"] = "TARJETA_CREDITO",
            ["numeroTarjeta"] = tarjeta,
            ["nombreTitularForm"] = titular,
            ["vencimiento"] = vencimiento ?? VencimientoVigente(),
            ["cvv"] = cvv
        };
        return client.PostAsync("/Compras/Pagar?reservaId=" + reservaId, new FormUrlEncodedContent(form));
    }

    protected (IServiceScope scope, AerolineaMongoContext db, UserManager<ApplicationUser> users) Servicios()
    {
        var scope = Factory.Services.CreateScope();
        return (scope,
            scope.ServiceProvider.GetRequiredService<AerolineaMongoContext>(),
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
    }

    protected static string NuevoUsuarioId(string prefijo) => prefijo + "-user-" + Guid.NewGuid().ToString("N");

    protected static string NuevoObjectId() => ObjectId.GenerateNewId().ToString();
}
