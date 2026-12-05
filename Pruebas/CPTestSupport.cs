using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

public abstract class CPTestSupport
{
    protected readonly AerolineaWebFactory Factory;

    protected CPTestSupport(AerolineaWebFactory factory) => Factory = factory;

    protected async Task<HttpClient> ClienteAutenticadoAsync(string username, string password)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var page = await client.GetAsync("/Identity/Account/Login");
        var html = await page.Content.ReadAsStringAsync();
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = TokenAntifalsificacion(html),
            ["Input.Usuario"] = username,
            ["Input.Password"] = password,
            ["Input.RememberMe"] = "false"
        };
        var response = await client.PostAsync("/Identity/Account/Login", new FormUrlEncodedContent(form));
        if (response.StatusCode != HttpStatusCode.Redirect)
        {
            client.Dispose();
            throw new InvalidOperationException($"No se pudo iniciar sesión como {username}; HTTP {(int)response.StatusCode}.");
        }
        return client;
    }

    protected static string TokenAntifalsificacion(string html)
    {
        var input = Regex.Match(html, @"<input\b(?=[^>]*name=""__RequestVerificationToken"")[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(input.Success, "No se encontró el token antifalsificación en el formulario.");
        var value = Regex.Match(input.Value, @"\bvalue=""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
        Assert.False(string.IsNullOrWhiteSpace(value));
        return WebUtility.HtmlDecode(value);
    }

    protected static string InputValue(string html, string name)
    {
        var input = Regex.Match(html, $@"<input\b(?=[^>]*name=""{Regex.Escape(name)}"")[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(input.Success, $"No se encontró el campo {name} en el formulario.");
        var value = Regex.Match(input.Value, @"\bvalue=""([^""]*)""", RegexOptions.IgnoreCase).Groups[1].Value;
        return WebUtility.HtmlDecode(value);
    }

    protected static int DiaSemana(DateTime date) => ((int)date.DayOfWeek + 6) % 7 + 1;

    protected static DateTime ProximaFecha(int day)
    {
        var date = DateTime.UtcNow.Date.AddDays(1);
        while (DiaSemana(date) != day) date = date.AddDays(1);
        return DateTime.SpecifyKind(date, DateTimeKind.Utc);
    }

    protected static async Task<Vuelo> VueloFuturoDisponibleAsync(AerolineaMongoContext db, ServicioReservas service)
    {
        var now = DateTime.UtcNow;
        var start = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var flights = await db.Vuelos.Find(v => v.fechaOperacion >= start
            && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO")
            && v.aeronave != null).SortBy(v => v.fechaOperacion).ToListAsync();
        foreach (var flight in flights)
        {
            if (ServicioReservas.SalidaUtc(flight) <= now) continue;
            if (await service.MotivoNoReservableAsync(flight, 1) == null) return flight;
        }
        throw new InvalidOperationException("No hay vuelos futuros reservables en MongoDB para ejecutar este caso.");
    }

    protected static Pasajero PasajeroValido(string prefix) => new()
    {
        tipoDocumentoCodigo = "PASAPORTE",
        numeroDocumento = prefix + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
        nombres = "Pasajero Prueba",
        apellidos = "Caso Automatizado"
    };

    protected static Reserva ReservaSemilla(string prefix, string? userId = null)
    {
        var number = Random.Shared.Next(10_000_000, 99_999_999);
        return new Reserva
        {
            _id = ObjectId.GenerateNewId().ToString(),
            idSql = NewSqlId(),
            codigoReserva = "RV" + number.ToString("D8", CultureInfo.InvariantCulture),
            usuarioId = userId ?? prefix + "-user-" + Guid.NewGuid().ToString("N"),
            fechaCreacion = DateTime.UtcNow,
            fechaExpiracion = DateTime.UtcNow.AddMinutes(25),
            estado = "PENDIENTE"
        };
    }

    protected static Asignacion AsignacionSemilla(string reservationId, string flightId, int seat) => new()
    {
        _id = ObjectId.GenerateNewId().ToString(),
        idSql = NewSqlId(),
        reservaId = reservationId,
        pasajeroId = ObjectId.GenerateNewId().ToString(),
        vueloId = flightId,
        numeroAsiento = seat,
        importeTramo = 100,
        estado = "PENDIENTE",
        fechaAsignacion = DateTime.UtcNow
    };

    protected static async Task LimpiarReservaAsync(AerolineaMongoContext db, string reservationId)
    {
        await db.Compras.DeleteManyAsync(c => c.reservaId == reservationId);
        await db.Asignaciones.DeleteManyAsync(a => a.reservaId == reservationId);
        await db.Reservas.DeleteOneAsync(r => r._id == reservationId);
    }

    protected static int NewSqlId() => Random.Shared.Next(1_000_000_000, 1_900_000_000);

    protected static Ruta NuevaRuta(Ruta baseRoute, int frequencyId, int day, string departure, string arrival) => new()
    {
        _id = ObjectId.GenerateNewId().ToString(),
        idSql = NewSqlId(),
        origen = baseRoute.origen,
        destino = baseRoute.destino,
        tarifaReferencial = baseRoute.tarifaReferencial,
        activa = true,
        frecuencias = new List<FrecuenciaRuta>
        {
            new() { idSql = frequencyId, diaSemana = day, horaSalida = departure, horaLlegada = arrival, activa = true }
        }
    };

    protected static Aeronave NuevaAeronave(string state)
    {
        var id = ObjectId.GenerateNewId().ToString();
        return new Aeronave
        {
            _id = id,
            idSql = NewSqlId(),
            matricula = "TST-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            estado = state,
            modelo = new ModeloAeronave { idSql = NewSqlId(), fabricante = "Test", nombre = "Test Jet", capacidadAsientos = 7 },
            asientos = Enumerable.Range(1, 7).Select(n => new Asiento
            {
                numeroAsiento = n,
                codigo = "" + n + "A",
                fila = n,
                lado = "D",
                ubicacion = "Ventana"
            }).ToList()
        };
    }

    protected static Vuelo NuevoVuelo(Ruta route, FrecuenciaRuta frequency, Aeronave aircraft, DateTime date) => new()
    {
        _id = ObjectId.GenerateNewId().ToString(),
        idSql = NewSqlId(),
        fechaOperacion = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc),
        estado = "PROGRAMADO",
        ruta = new RutaVuelo
        {
            rutaId = route._id,
            tarifaReferencial = route.tarifaReferencial,
            origen = route.origen,
            destino = route.destino
        },
        frecuencia = new FrecuenciaVuelo
        {
            idSql = frequency.idSql,
            diaSemana = frequency.diaSemana,
            horaSalida = frequency.horaSalida,
            horaLlegada = frequency.horaLlegada
        },
        aeronave = new AeronaveVuelo
        {
            aeronaveId = aircraft._id,
            matricula = aircraft.matricula,
            modelo = aircraft.modelo.nombre,
            fabricante = aircraft.modelo.fabricante,
            capacidadAsientos = aircraft.modelo.capacidadAsientos
        }
    };

    protected static Vuelo VueloDePrueba(DateTime date, string departure, string arrival, int capacity) => new()
    {
        _id = ObjectId.GenerateNewId().ToString(),
        idSql = 1,
        fechaOperacion = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc),
        estado = "PROGRAMADO",
        frecuencia = new FrecuenciaVuelo { idSql = 1, diaSemana = DiaSemana(date), horaSalida = departure, horaLlegada = arrival },
        ruta = new RutaVuelo
        {
            rutaId = ObjectId.GenerateNewId().ToString(),
            tarifaReferencial = 100,
            origen = new AeropuertoResumen { aeropuertoId = ObjectId.GenerateNewId().ToString(), codigoIATA = "UIO", nombre = "Quito", localidad = "Quito" },
            destino = new AeropuertoResumen { aeropuertoId = ObjectId.GenerateNewId().ToString(), codigoIATA = "GYE", nombre = "Guayaquil", localidad = "Guayaquil" }
        },
        aeronave = new AeronaveVuelo { aeronaveId = ObjectId.GenerateNewId().ToString(), matricula = "TEST", modelo = "Test", fabricante = "Test", capacidadAsientos = capacity }
    };

    protected async Task<string> PostCrearVueloAsync(HttpClient client, int frequencyId, DateTime date, string aircraftId)
    {
        var page = await client.GetAsync("/Vuelos/Create");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = TokenAntifalsificacion(html),
            ["frecuenciaIdSql"] = frequencyId.ToString(CultureInfo.InvariantCulture),
            ["fechaOperacion"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["aeronaveId"] = aircraftId,
            ["estado"] = "PROGRAMADO"
        };
        var response = await client.PostAsync("/Vuelos/Create", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    protected static async Task<TemporaryIdentity> CrearUsuarioTemporalAsync(UserManager<ApplicationUser> users, string prefix)
    {
        var username = prefix.ToLowerInvariant() + "_" + Guid.NewGuid().ToString("N");
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = username,
            Email = username + "@example.com",
            Nombres = "Usuario Prueba",
            Apellidos = "Integracion",
            EmailConfirmed = true
        };
        var result = await users.CreateAsync(user, "Prueba123");
        Assert.True(result.Succeeded, string.Join(" | ", result.Errors.Select(e => e.Description)));
        var role = await users.AddToRoleAsync(user, RolesUsuarios.Pasajero);
        Assert.True(role.Succeeded, string.Join(" | ", role.Errors.Select(e => e.Description)));
        return new TemporaryIdentity(user, "Prueba123");
    }

    protected static async Task EliminarUsuarioTemporalAsync(UserManager<ApplicationUser> users, TemporaryIdentity identity)
    {
        var stored = await users.FindByIdAsync(identity.Id);
        if (stored != null) await users.DeleteAsync(stored);
    }

    protected sealed record TemporaryIdentity(ApplicationUser User, string Password)
    {
        public string Id => User.Id;
        public string? UserName => User.UserName;
    }
}
