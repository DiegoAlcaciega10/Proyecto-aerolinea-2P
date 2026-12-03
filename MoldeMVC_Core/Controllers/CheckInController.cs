using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // MOD-07 (pantalla 15): check-in (DP-12, DP-13, RF-035/036/037, RT-05).
    [Authorize]
    public class CheckInController : Controller
    {
        private const string MensajeDenegado = "No fue posible registrar el check-in con los datos indicados.";

        private readonly AerolineaMongoContext _db;
        private readonly ServicioReservas _servicio;
        private readonly IConfiguration _configuration;

        public CheckInController(AerolineaMongoContext db, ServicioReservas servicio, IConfiguration configuration)
        {
            _db = db;
            _servicio = servicio;
            _configuration = configuration;
        }

        private string UsuarioActualId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private bool EsPersonal => User.IsInRole(RolesUsuarios.Counter)
            || User.IsInRole(RolesUsuarios.Administrador)
            || User.IsInRole(RolesUsuarios.Superusuario);

        private int HorasApertura => _configuration.GetValue("CheckIn:HorasApertura", 24);
        private int MinutosCierre => _configuration.GetValue("CheckIn:MinutosCierre", 60);

        // ============================================================
        // Pantalla 15: asignaciones elegibles / estado de check-in
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Index(string? codigo, string? documento)
        {
            codigo = codigo?.Trim().ToUpperInvariant();
            documento = documento?.Trim();
            await _servicio.ProcesarExpiracionesAsync();

            ViewBag.Codigo = codigo;
            ViewBag.Documento = documento;
            ViewBag.EsPersonal = EsPersonal;
            ViewBag.HorasApertura = HorasApertura;
            ViewBag.MinutosCierre = MinutosCierre;

            var reservas = new List<Reserva>();
            bool busco = !string.IsNullOrEmpty(codigo) || !string.IsNullOrEmpty(documento);
            string? aviso = null;

            if (busco && !string.IsNullOrEmpty(codigo) && !Regex.IsMatch(codigo, @"^RV\d{8}$"))
            {
                aviso = "El código de reserva debe tener el formato RV seguido de 8 dígitos.";
            }
            else if (busco && !EsPersonal && string.IsNullOrEmpty(codigo))
            {
                aviso = "Indique el código de la reserva.";
            }
            else if (EsPersonal && !busco)
            {
                // El personal asiste buscando por codigo de reserva o documento (DP-13)
            }
            else
            {
                var fr = Builders<Reserva>.Filter;
                var filtro = FilterDefinition<Reserva>.Empty;
                if (!EsPersonal)
                {
                    filtro &= fr.Eq(r => r.usuarioId, UsuarioActualId);
                }
                if (!string.IsNullOrEmpty(codigo))
                {
                    filtro &= fr.Eq(r => r.codigoReserva, codigo);
                }
                if (!string.IsNullOrEmpty(documento))
                {
                    var pids = await _db.Pasajeros.Find(p => p.numeroDocumento == documento).Project(p => p._id).ToListAsync();
                    var rids = pids.Count == 0
                        ? new List<string>()
                        : await _db.Asignaciones.Find(a => pids.Contains(a.pasajeroId)).Project(a => a.reservaId).ToListAsync();
                    filtro &= fr.In(r => r._id, rids.Distinct().ToList());
                }
                reservas = await _db.Reservas.Find(filtro).SortByDescending(r => r.fechaCreacion).Limit(20).ToListAsync();
                if (busco && reservas.Count == 0)
                {
                    aviso = "No se encontró ninguna reserva con los datos indicados.";
                }
            }

            var asignaciones = new List<Asignacion>();
            var codigos = new Dictionary<string, string>();
            var elegibles = new HashSet<string>();
            var textos = new Dictionary<string, string>();

            foreach (var reserva in reservas)
            {
                await DetalleReservaLoader.CargarAsync(_db, reserva);
                var vuelosPorId = reserva.Vuelos.ToDictionary(v => v._id);
                foreach (var a in reserva.Asignaciones)
                {
                    // El personal con filtro de documento solo ve al pasajero buscado
                    if (!string.IsNullOrEmpty(documento) && !a.PasajeroTexto.Contains("(" + documento + ")"))
                    {
                        continue;
                    }
                    if (a.estado != "PENDIENTE" && a.estado != "CONFIRMADA")
                    {
                        continue;
                    }
                    vuelosPorId.TryGetValue(a.vueloId, out var vuelo);
                    var (elegible, texto) = Evaluar(reserva, a, vuelo);
                    asignaciones.Add(a);
                    codigos[a._id] = reserva.CodigoTexto;
                    textos[a._id] = texto;
                    if (elegible)
                    {
                        elegibles.Add(a._id);
                    }
                }
            }

            if (!busco || asignaciones.Count > 0)
            {
                // sin aviso
            }
            else if (aviso == null)
            {
                aviso = "No hay pasajeros con asiento activo para esta búsqueda.";
            }
            if (!EsPersonal && !busco && asignaciones.Count == 0)
            {
                aviso = "Aún no tiene reservas con asientos activos para check-in.";
            }

            ViewBag.Aviso = aviso;
            ViewBag.Codigos = codigos;
            ViewBag.Elegibles = elegibles;
            ViewBag.Textos = textos;
            return View(asignaciones.OrderBy(a => codigos[a._id]).ThenBy(a => a.vueloId).ThenBy(a => a.numeroAsiento).ToList());
        }

        // ============================================================
        // Confirmar check-in de una asignacion (RT-05, 11.3.6)
        // ============================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmar(string? asignacionId, string? codigo, string? documento)
        {
            var volver = RedirectToAction(nameof(Index), new { codigo, documento });
            if (asignacionId == null || !ObjectId.TryParse(asignacionId, out _))
            {
                TempData["Error"] = MensajeDenegado;
                return volver;
            }

            await _servicio.ProcesarExpiracionesAsync();
            var asignacion = await _db.Asignaciones.Find(a => a._id == asignacionId).FirstOrDefaultAsync();
            var reserva = asignacion == null ? null : await _db.Reservas.Find(r => r._id == asignacion.reservaId).FirstOrDefaultAsync();
            // CP-021: misma respuesta si no existe o no es suya (no se revelan datos ajenos)
            if (asignacion == null || reserva == null || !ServicioReservas.PuedeOperar(reserva, User))
            {
                TempData["Error"] = MensajeDenegado;
                return volver;
            }
            var vuelo = await _db.Vuelos.Find(v => v._id == asignacion.vueloId).FirstOrDefaultAsync();

            var (elegible, motivo) = Evaluar(reserva, asignacion, vuelo);
            if (!elegible)
            {
                TempData["Error"] = "No se puede registrar el check-in: " + motivo.TrimEnd('.') + ".";
                return volver;
            }

            try
            {
                // Solo se trae el documento con el mayor checkIn.idSql (consulta ordenada + Limit 1)
                var ultimoCheckIn = await _db.Asignaciones
                    .Find(Builders<Asignacion>.Filter.Ne(a => a.checkIn, null))
                    .Sort(Builders<Asignacion>.Sort.Descending("checkIn.idSql"))
                    .Limit(1)
                    .Project(a => a.checkIn!.idSql)
                    .ToListAsync();
                int idSql = (ultimoCheckIn.Count == 0 ? 0 : ultimoCheckIn[0]) + 1;

                var fa = Builders<Asignacion>.Filter;
                // Atomico: solo si no hay check-in vigente (o esta ANULADO) y la asignacion sigue CONFIRMADA
                var filtro = fa.Eq(a => a._id, asignacionId)
                           & fa.Eq(a => a.estado, "CONFIRMADA")
                           & (fa.Eq(a => a.checkIn, null) | fa.Eq("checkIn.estado", "ANULADO"));
                var resultado = await _db.Asignaciones.UpdateOneAsync(filtro,
                    Builders<Asignacion>.Update.Set(a => a.checkIn, new CheckIn
                    {
                        idSql = idSql,
                        fechaRegistro = DateTime.UtcNow,
                        estado = "COMPLETADO"
                    }));
                if (resultado.ModifiedCount == 0)
                {
                    TempData["Error"] = "El check-in de este pasajero ya fue registrado o la reserva cambió de estado.";
                    return volver;
                }
            }
            catch (MongoException)
            {
                TempData["Error"] = "No se pudo registrar el check-in. Inténtelo nuevamente.";
                return volver;
            }

            var pasajero = await _db.Pasajeros.Find(p => p._id == asignacion.pasajeroId).FirstOrDefaultAsync();
            TempData["Mensaje"] = "Check-in completado" + (pasajero != null ? " para " + pasajero.NombreCompleto : "") + ". ¡Buen viaje!";
            return volver;
        }

        // ============================================================
        // Elegibilidad (DP-12). Devuelve (elegible, texto para el usuario)
        // ============================================================
        private (bool elegible, string texto) Evaluar(Reserva reserva, Asignacion a, Vuelo? vuelo)
        {
            if (a.checkIn != null && a.checkIn.estado == "COMPLETADO")
            {
                return (false, "Check-in ya completado.");
            }
            if (reserva.estado != "CONFIRMADA" || a.estado != "CONFIRMADA")
            {
                return (false, "Disponible solo para reservas pagadas (la reserva está " + reserva.EstadoTexto.ToLower() + ").");
            }
            if (vuelo == null)
            {
                return (false, "No se encontró el vuelo.");
            }
            if (vuelo.estado == "CANCELADO")
            {
                return (false, "El vuelo fue cancelado.");
            }
            if (vuelo.estado == "COMPLETADO")
            {
                return (false, "El vuelo ya salió.");
            }

            var salida = ServicioReservas.SalidaUtc(vuelo);
            var apertura = salida.AddHours(-HorasApertura);
            var cierre = salida.AddMinutes(-MinutosCierre);
            var ahora = DateTime.UtcNow;
            if (ahora < apertura)
            {
                return (false, "Aún no está habilitado: abre el " + Local(apertura) + " (" + HorasApertura + " h antes de la salida).");
            }
            if (ahora > cierre)
            {
                return (false, "Check-in cerrado desde el " + Local(cierre) + " (" + MinutosCierre + " min antes de la salida).");
            }
            return (true, "Habilitado hasta el " + Local(cierre) + ".");
        }

        // Hora de Ecuador para mostrar al usuario
        private static string Local(DateTime utc) =>
            (utc - ServicioReservas.DesfaseEcuador).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    }
}
