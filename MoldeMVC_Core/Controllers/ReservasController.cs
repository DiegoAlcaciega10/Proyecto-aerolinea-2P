using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Controllers
{
    [Authorize]
    public class ReservasController : Controller
    {
        private readonly AerolineaMongoContext _db;        private readonly UserManager<ApplicationUser> _userManager;

        public ReservasController(AerolineaMongoContext db, UserManager<ApplicationUser> userManager)
        {
            _db = db;            _userManager = userManager;
        }

        private string UsuarioActualId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // Reserva en curso de la sesion: solo vale si pertenece al usuario actual; si no, se descarta
        private ReservaEnCurso? ObtenerCurso()
        {
            var curso = HttpContext.Session.GetObject<ReservaEnCurso>(ReservaEnCurso.ClaveSesion);
            if (curso != null && (string.IsNullOrEmpty(curso.UsuarioId) || curso.UsuarioId != UsuarioActualId))
            {
                HttpContext.Session.Remove(ReservaEnCurso.ClaveSesion);
                TempData["Mensaje"] = "La reserva en curso pertenecía a otra sesión de usuario y se descartó. Inicie la búsqueda nuevamente.";
                return null;
            }
            return curso;
        }

        // ============================================================
        // Pantalla 8: seleccion de asientos
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> SeleccionAsiento(string? vueloId, int pasajeros = 1)
        {
            int cantidad = Math.Min(Vuelo.CapacidadMaxima, Math.Max(1, pasajeros));
            if (string.IsNullOrEmpty(vueloId) || !ObjectId.TryParse(vueloId, out _))
            {
                return NotFound();
            }

            await Reserva.ProcesarExpiracionesAsync(_db);
            var vuelo = await _db.Vuelos.Find(v => v._id == vueloId).FirstOrDefaultAsync();
            var motivo = await Vuelo.MotivoNoReservableAsync(_db, vuelo, cantidad);
            if (motivo != null || vuelo == null)
            {
                TempData["Mensaje"] = motivo ?? "El vuelo seleccionado no existe.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            await CargarMapaAsync(vuelo, cantidad);
            return View(vuelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SeleccionAsiento(string? vueloId, int pasajeros, int[]? asientos)
        {
            int cantidad = Math.Min(Vuelo.CapacidadMaxima, Math.Max(1, pasajeros));
            if (string.IsNullOrEmpty(vueloId) || !ObjectId.TryParse(vueloId, out _))
            {
                return NotFound();
            }

            await Reserva.ProcesarExpiracionesAsync(_db);
            var vuelo = await _db.Vuelos.Find(v => v._id == vueloId).FirstOrDefaultAsync();
            var motivo = await Vuelo.MotivoNoReservableAsync(_db, vuelo, cantidad);
            if (motivo != null || vuelo == null)
            {
                TempData["Mensaje"] = motivo ?? "El vuelo seleccionado no existe.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            var elegidos = (asientos ?? Array.Empty<int>()).Distinct().ToList();
            string? error = null;
            if (elegidos.Count != cantidad)
            {
                error = "Seleccione exactamente " + cantidad + (cantidad == 1 ? " asiento." : " asientos.");
            }
            else
            {
                var ocupados = await Vuelo.ObtenerAsientosOcupadosAsync(_db, vueloId);
                if (elegidos.Any(ocupados.Contains))
                {
                    error = Reserva.MensajeAsientoNoDisponible + ".";
                }
            }

            if (error != null)
            {
                ModelState.AddModelError("", error);
                await CargarMapaAsync(vuelo, cantidad);
                return View(vuelo);
            }

            var actual = ObtenerCurso();
            var nueva = new ReservaEnCurso { UsuarioId = UsuarioActualId, VueloId = vueloId, Asientos = elegidos.OrderBy(n => n).ToList() };
            if (actual != null && actual.VueloId == vueloId)
            {
                nueva.Pasajeros = actual.Pasajeros.Take(nueva.Asientos.Count).ToList();
            }
            HttpContext.Session.SetObject(ReservaEnCurso.ClaveSesion, nueva);
            return RedirectToAction(nameof(Pasajeros));
        }

        private async Task CargarMapaAsync(Vuelo vuelo, int cantidad)
        {
            var aeronave = vuelo.aeronave == null
                ? null
                : await _db.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            var ocupan = await _db.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Eq(a => a.vueloId, vuelo._id));
            var estados = await _db.Catalogos.Find(c => c.tipo == "EstadoAsignacion").ToListAsync();
            vuelo.CalcularAsientosConEstado(aeronave, ocupan, estados);

            ViewData["ModoSeleccion"] = true;
            ViewData["MaxSeleccion"] = cantidad;
            ViewData["MostrarLeyenda"] = true;
            var curso = ObtenerCurso();
            if (curso != null && curso.VueloId == vuelo._id)
            {
                ViewData["Seleccionados"] = curso.Asientos;
            }
            ViewBag.Cantidad = cantidad;
        }

        // ============================================================
        // Pantalla 8 (itinerario con escalas, DP-09): un mapa de asientos por tramo
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> SeleccionItinerario(string? itinerarioId, int pasajeros = 1)
        {
            int cantidad = Math.Min(Vuelo.CapacidadMaxima, Math.Max(1, pasajeros));
            if (string.IsNullOrEmpty(itinerarioId) || !ObjectId.TryParse(itinerarioId, out _))
            {
                return NotFound();
            }

            var (itinerario, vuelos, error) = await CargarItinerarioAsync(itinerarioId, cantidad);
            if (itinerario == null)
            {
                return NotFound();
            }
            if (error != null)
            {
                TempData["Mensaje"] = error;
                return RedirectToAction("Buscar", "Vuelos");
            }

            await CargarMapasItinerarioAsync(vuelos, cantidad);
            return View(itinerario);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ActionName("SeleccionItinerario")]
        public async Task<IActionResult> SeleccionItinerarioPost(string? itinerarioId, int pasajeros)
        {
            int cantidad = Math.Min(Vuelo.CapacidadMaxima, Math.Max(1, pasajeros));
            if (string.IsNullOrEmpty(itinerarioId) || !ObjectId.TryParse(itinerarioId, out _))
            {
                return NotFound();
            }

            var (itinerario, vuelos, errorItinerario) = await CargarItinerarioAsync(itinerarioId, cantidad);
            if (itinerario == null)
            {
                return NotFound();
            }
            if (errorItinerario != null)
            {
                TempData["Mensaje"] = errorItinerario;
                return RedirectToAction("Buscar", "Vuelos");
            }

            // Un campo "asientos_{vueloId}" por tramo
            var porVuelo = new Dictionary<string, List<int>>();
            string? error = null;
            foreach (var v in vuelos)
            {
                var elegidos = Request.Form["asientos_" + v._id]
                    .Select(s => int.TryParse(s, out var n) ? n : -1)
                    .Where(n => n > 0).Distinct().OrderBy(n => n).ToList();
                if (elegidos.Count != cantidad)
                {
                    error = "Seleccione exactamente " + cantidad + (cantidad == 1 ? " asiento" : " asientos") + " en cada tramo.";
                    break;
                }
                var ocupados = await Vuelo.ObtenerAsientosOcupadosAsync(_db, v._id);
                if (elegidos.Any(ocupados.Contains))
                {
                    error = Reserva.MensajeAsientoNoDisponible + ".";
                    break;
                }
                porVuelo[v._id] = elegidos;
            }

            if (error != null)
            {
                ModelState.AddModelError("", error);
                await CargarMapasItinerarioAsync(vuelos, cantidad);
                return View(itinerario);
            }

            var actual = ObtenerCurso();
            var nueva = new ReservaEnCurso
            {
                UsuarioId = UsuarioActualId,
                ItinerarioId = itinerarioId,
                VueloIds = vuelos.Select(v => v._id).ToList(),
                AsientosPorVuelo = porVuelo,
                VueloId = vuelos[0]._id,
                Asientos = porVuelo[vuelos[0]._id]
            };
            if (actual != null && actual.ItinerarioId == itinerarioId)
            {
                nueva.Pasajeros = actual.Pasajeros.Take(cantidad).ToList();
            }
            HttpContext.Session.SetObject(ReservaEnCurso.ClaveSesion, nueva);
            return RedirectToAction(nameof(Pasajeros));
        }

        // Carga el itinerario y sus vuelos en orden; error != null si no se puede reservar
        private async Task<(Itinerario? itinerario, List<Vuelo> vuelos, string? error)> CargarItinerarioAsync(string itinerarioId, int cantidad)
        {
            await Reserva.ProcesarExpiracionesAsync(_db);
            var itinerario = await _db.Itinerarios.Find(i => i._id == itinerarioId).FirstOrDefaultAsync();
            if (itinerario == null)
            {
                return (null, new List<Vuelo>(), null);
            }
            if (itinerario.estado != "ACTIVO")
            {
                return (itinerario, new List<Vuelo>(), "El itinerario no está activo y no admite reservas.");
            }

            var ids = itinerario.tramos.OrderBy(t => t.orden).Select(t => t.vueloId).ToList();
            var encontrados = ids.Count == 0
                ? new List<Vuelo>()
                : await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync();
            var vuelos = new List<Vuelo>();
            foreach (var id in ids)
            {
                var v = encontrados.FirstOrDefault(x => x._id == id);
                var motivo = await Vuelo.MotivoNoReservableAsync(_db, v, cantidad);
                if (motivo != null || v == null)
                {
                    return (itinerario, vuelos, motivo ?? "El vuelo seleccionado no existe.");
                }
                vuelos.Add(v);
            }
            if (vuelos.Count == 0)
            {
                return (itinerario, vuelos, "El itinerario no tiene tramos.");
            }
            var conexion = Vuelo.MotivoConexion(vuelos);
            return (itinerario, vuelos, conexion);
        }

        private async Task CargarMapasItinerarioAsync(List<Vuelo> vuelos, int cantidad)
        {
            var estados = await _db.Catalogos.Find(c => c.tipo == "EstadoAsignacion").ToListAsync();
            foreach (var vuelo in vuelos)
            {
                var aeronave = vuelo.aeronave == null
                    ? null
                    : await _db.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
                var ocupan = await _db.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Eq(a => a.vueloId, vuelo._id));
                vuelo.CalcularAsientosConEstado(aeronave, ocupan, estados);
            }

            var curso = ObtenerCurso();
            ViewData["Tramos"] = vuelos;
            ViewData["SeleccionadosPorVuelo"] = curso != null && curso.EsItinerario ? curso.AsientosPorVuelo : new Dictionary<string, List<int>>();
            ViewBag.Cantidad = cantidad;
        }

        // ============================================================
        // Pantalla 9: datos de los pasajeros
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Pasajeros()
        {
            var curso = ObtenerCurso();
            if (curso == null || curso.Asientos.Count == 0)
            {
                TempData["Mensaje"] = "Seleccione primero el vuelo y los asientos.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            var lista = curso.Pasajeros.Take(curso.Asientos.Count).ToList();
            // Un formulario por cada asiento elegido
            while (lista.Count < curso.Asientos.Count)
            {
                lista.Add(new Pasajero());
            }
            await CargarPasajerosViewAsync(curso);
            return View(lista);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pasajeros(List<Pasajero>? pasajeros, string? accion)
        {
            var curso = ObtenerCurso();
            if (curso == null || curso.Asientos.Count == 0)
            {
                TempData["Mensaje"] = "Seleccione primero el vuelo y los asientos.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            pasajeros ??= new List<Pasajero>();
            if (pasajeros.Count > curso.Asientos.Count)
            {
                pasajeros = pasajeros.Take(curso.Asientos.Count).ToList();
            }

            // Anadir / quitar un formulario sin validar todavia
            if (accion == "agregar" || accion == "quitar")
            {
                if (accion == "agregar" && pasajeros.Count < curso.Asientos.Count)
                {
                    pasajeros.Add(new Pasajero());
                }
                else if (accion == "quitar" && pasajeros.Count > 1)
                {
                    pasajeros.RemoveAt(pasajeros.Count - 1);
                }
                curso.Pasajeros = pasajeros;
                HttpContext.Session.SetObject(ReservaEnCurso.ClaveSesion, curso);
                ModelState.Clear();
                await CargarPasajerosViewAsync(curso);
                return View(pasajeros);
            }

            // RF-017: documentos repetidos
            for (int i = 0; i < pasajeros.Count; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    if (!string.IsNullOrWhiteSpace(pasajeros[i].numeroDocumento)
                        && pasajeros[i].tipoDocumentoCodigo == pasajeros[j].tipoDocumentoCodigo
                        && string.Equals(pasajeros[i].numeroDocumento?.Trim(), pasajeros[j].numeroDocumento?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        ModelState.AddModelError("pasajeros[" + i + "].numeroDocumento", "Este documento ya está registrado para otro pasajero de la reserva.");
                    }
                }
            }
            if (pasajeros.Count != curso.Asientos.Count)
            {
                ModelState.AddModelError("", "Debe registrar un pasajero por cada asiento seleccionado (" + curso.Asientos.Count + ").");
            }

            var tipos = await _db.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad").ToListAsync();
            foreach (var p in pasajeros)
            {
                var tipo = tipos.FirstOrDefault(t => t.codigo == p.tipoDocumentoCodigo);
                if (tipo != null)
                {
                    p.tipoDocumento = new TipoDocumentoPasajero { codigo = tipo.codigo, descripcion = tipo.descripcion };
                }
            }

            if (!ModelState.IsValid)
            {
                await CargarPasajerosViewAsync(curso);
                return View(pasajeros);
            }

            curso.Pasajeros = pasajeros;
            HttpContext.Session.SetObject(ReservaEnCurso.ClaveSesion, curso);
            return RedirectToAction(nameof(Confirmar));
        }

        private async Task CargarPasajerosViewAsync(ReservaEnCurso curso)
        {
            var tipos = await _db.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad").ToListAsync();
            ViewBag.TiposDocumento = new SelectList(tipos, "codigo", "descripcion");
            ViewBag.Asientos = await CodigosAsientosAsync(curso.VueloId, curso.Asientos);
            ViewBag.MaxPasajeros = curso.Asientos.Count;
            ViewBag.Vuelo = await _db.Vuelos.Find(v => v._id == curso.VueloId).FirstOrDefaultAsync();
            ViewBag.EsItinerario = curso.EsItinerario;
            ViewBag.ItinerarioId = curso.ItinerarioId;
            if (curso.EsItinerario)
            {
                ViewBag.Tramos = await TramosConCodigosAsync(curso);
            }
        }

        // Vuelos del itinerario en curso con el codigo legible de los asientos elegidos (mismo orden que los pasajeros)
        private async Task<List<(Vuelo vuelo, List<string> codigos)>> TramosConCodigosAsync(ReservaEnCurso curso)
        {
            var tramos = new List<(Vuelo vuelo, List<string> codigos)>();
            foreach (var id in curso.VueloIds)
            {
                var vuelo = await _db.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
                if (vuelo != null)
                {
                    tramos.Add((vuelo, await CodigosAsientosAsync(id, curso.AsientosPorVuelo.GetValueOrDefault(id) ?? new List<int>())));
                }
            }
            return tramos;
        }

        // Codigo legible (12A) de cada numero de asiento del vuelo, en el orden recibido
        private async Task<List<string>> CodigosAsientosAsync(string vueloId, List<int> numeros)
        {
            var vuelo = await _db.Vuelos.Find(v => v._id == vueloId).FirstOrDefaultAsync();
            var aeronave = vuelo?.aeronave == null
                ? null
                : await _db.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            return numeros
                .Select(n => aeronave?.asientos.FirstOrDefault(a => a.numeroAsiento == n)?.codigo ?? n.ToString())
                .ToList();
        }

        // ============================================================
        // Pantalla 10: confirmacion y creacion de la reserva
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Confirmar()
        {
            var curso = ObtenerCurso();
            if (curso == null || curso.Asientos.Count == 0)
            {
                TempData["Mensaje"] = "Seleccione primero el vuelo y los asientos.";
                return RedirectToAction("Buscar", "Vuelos");
            }
            if (curso.Pasajeros.Count != curso.Asientos.Count)
            {
                return RedirectToAction(nameof(Pasajeros));
            }

            if (curso.EsItinerario)
            {
                var (itinerario, vuelosIt, errorIt) = await CargarItinerarioAsync(curso.ItinerarioId!, curso.Asientos.Count);
                if (errorIt != null || itinerario == null)
                {
                    TempData["Mensaje"] = errorIt ?? "El itinerario seleccionado no existe.";
                    return RedirectToAction("Buscar", "Vuelos");
                }
                ViewBag.Curso = curso;
                ViewBag.Asientos = await CodigosAsientosAsync(curso.VueloId, curso.Asientos);
                ViewBag.Tramos = await TramosConCodigosAsync(curso);
                ViewBag.Itinerario = itinerario;
                ViewBag.Total = vuelosIt.Sum(v => v.ruta.tarifaReferencial) * curso.Asientos.Count;
                ViewBag.Minutos = Reserva.MinutosRetencion;
                return View(vuelosIt[0]);
            }

            await Reserva.ProcesarExpiracionesAsync(_db);
            var vuelo = await _db.Vuelos.Find(v => v._id == curso.VueloId).FirstOrDefaultAsync();
            var motivo = await Vuelo.MotivoNoReservableAsync(_db, vuelo, curso.Asientos.Count);
            if (motivo != null || vuelo == null)
            {
                TempData["Mensaje"] = motivo ?? "El vuelo seleccionado no existe.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            ViewBag.Curso = curso;
            ViewBag.Asientos = await CodigosAsientosAsync(curso.VueloId, curso.Asientos);
            ViewBag.Total = vuelo.ruta.tarifaReferencial * curso.Asientos.Count;
            ViewBag.Minutos = Reserva.MinutosRetencion;
            return View(vuelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ActionName("Confirmar")]
        public async Task<IActionResult> ConfirmarPost()
        {
            var curso = ObtenerCurso();
            if (curso == null || curso.Asientos.Count == 0 || curso.Pasajeros.Count != curso.Asientos.Count)
            {
                TempData["Mensaje"] = "La reserva en curso ya no está disponible. Vuelva a iniciarla.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            Reserva? reserva;
            string? error;
            if (curso.EsItinerario)
            {
                // El pasajero i ocupa el asiento i de cada tramo
                var porTramo = curso.Pasajeros
                    .Select((p, i) => (pasajero: p, asientos: curso.VueloIds.ToDictionary(id => id, id => curso.AsientosPorVuelo[id][i])))
                    .ToList();
                (reserva, error) = await Reserva.CrearReservaItinerarioAsync(_db, UsuarioActualId, curso.ItinerarioId!, porTramo);
            }
            else
            {
                var seleccion = curso.Pasajeros
                    .Select((p, i) => (pasajero: p, numeroAsiento: curso.Asientos[i]))
                    .ToList();
                (reserva, error) = await Reserva.CrearReservaAsync(_db, UsuarioActualId, curso.VueloId, seleccion);
            }
            if (reserva == null)
            {
                TempData["Error"] = error ?? "No se pudo registrar la reserva.";
                if (error != null && error.StartsWith(Reserva.MensajeAsientoNoDisponible))
                {
                    return curso.EsItinerario
                        ? RedirectToAction(nameof(SeleccionItinerario), new { itinerarioId = curso.ItinerarioId, pasajeros = curso.Asientos.Count })
                        : RedirectToAction(nameof(SeleccionAsiento), new { vueloId = curso.VueloId, pasajeros = curso.Asientos.Count });
                }
                return RedirectToAction(nameof(Confirmar));
            }

            HttpContext.Session.Remove(ReservaEnCurso.ClaveSesion);
            TempData["Mensaje"] = "Reserva registrada";
            return RedirectToAction(nameof(Details), new { id = reserva._id });
        }

        // ============================================================
        // Detalle de una reserva (titular o personal)
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Details(string? id)
        {
            if (id == null || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            await Reserva.ProcesarExpiracionesAsync(_db);
            var reserva = await _db.Reservas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }
            if (!reserva.PuedeOperar(User))
            {
                return Forbid();
            }

            await CompletarAsync(new List<Reserva> { reserva }, conTitularIndividual: true);
            return View(reserva);
        }

        // ============================================================
        // Pantalla 13: mis reservas
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> MisReservas(string? estado, DateTime? desde, DateTime? hasta)
        {
            await Reserva.ProcesarExpiracionesAsync(_db);

            var filtro = Builders<Reserva>.Filter.Eq(r => r.usuarioId, UsuarioActualId);
            if (!string.IsNullOrEmpty(estado))
            {
                filtro &= Builders<Reserva>.Filter.Eq(r => r.estado, estado);
            }
            var reservas = await _db.Reservas.Find(filtro).SortByDescending(r => r.fechaCreacion).ToListAsync();
            bool hayReservas = reservas.Count > 0 || !string.IsNullOrEmpty(estado)
                || await _db.Reservas.Find(r => r.usuarioId == UsuarioActualId).AnyAsync();

            await CompletarAsync(reservas);

            if (desde.HasValue && hasta.HasValue && desde.Value.Date > hasta.Value.Date)
            {
                ViewBag.ErrorFiltro = "La fecha inicial no puede ser posterior a la final.";
            }
            else
            {
                if (desde.HasValue)
                {
                    reservas = reservas.Where(r => r.FechaViaje.HasValue && r.FechaViaje.Value.Date >= desde.Value.Date).ToList();
                }
                if (hasta.HasValue)
                {
                    reservas = reservas.Where(r => r.FechaViaje.HasValue && r.FechaViaje.Value.Date <= hasta.Value.Date).ToList();
                }
            }

            await CargarEstadosAsync(estado);
            ViewBag.HayReservas = hayReservas;
            ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
            ViewBag.Hasta = hasta?.ToString("yyyy-MM-dd");
            return View(reservas);
        }

        // ============================================================
        // Pantalla 14: gestionar / cancelar
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Gestionar(string? id)
        {
            var (reserva, resultado) = await CargarParaGestionarAsync(id);
            if (resultado != null)
            {
                return resultado;
            }
            return View(reserva);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Gestionar(string? id, [Bind("motivoCancelacion")] Reserva form)
        {
            var (reserva, resultado) = await CargarParaGestionarAsync(id);
            if (resultado != null || reserva == null)
            {
                return resultado ?? NotFound();
            }

            if (ModelState.IsValid)
            {
                var error = await Reserva.CancelarReservaAsync(_db, reserva._id, User, form.motivoCancelacion);
                if (error == null)
                {
                    TempData["Mensaje"] = reserva.estado == "CONFIRMADA"
                        ? "Reserva cancelada. Se anuló la compra y se emitió la nota de crédito."
                        : "Reserva cancelada. Los asientos quedaron disponibles.";
                    return RedirectToAction(nameof(Details), new { id = reserva._id });
                }
                ModelState.AddModelError("", error);
            }

            reserva.motivoCancelacion = form.motivoCancelacion;
            return View(reserva);
        }

        private async Task<(Reserva? reserva, IActionResult? resultado)> CargarParaGestionarAsync(string? id)
        {
            if (id == null || !ObjectId.TryParse(id, out _))
            {
                return (null, NotFound());
            }
            await Reserva.ProcesarExpiracionesAsync(_db);
            var reserva = await _db.Reservas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return (null, NotFound());
            }
            if (!reserva.PuedeOperar(User))
            {
                return (null, Forbid());
            }
            await CompletarAsync(new List<Reserva> { reserva }, conTitularIndividual: true);
            return (reserva, null);
        }

        // ============================================================
        // Pantalla 20 (parte reservas, RF-044): todas las reservas
        // ============================================================
        [HttpGet]
        [Authorize(Roles = "Superusuario,Administrador,Counter")]
        public async Task<IActionResult> Index(string? codigo, string? estado, DateTime? desde, DateTime? hasta, string? usuario)
        {
            await Reserva.ProcesarExpiracionesAsync(_db);

            var fb = Builders<Reserva>.Filter;
            var filtro = FilterDefinition<Reserva>.Empty;
            if (!string.IsNullOrWhiteSpace(codigo))
            {
                var texto = codigo.Trim().ToUpper();
                filtro &= fb.Regex(r => r.codigoReserva, new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(texto), "i"));
            }
            if (!string.IsNullOrEmpty(estado))
            {
                filtro &= fb.Eq(r => r.estado, estado);
            }
            if (desde.HasValue)
            {
                filtro &= fb.Gte(r => r.fechaCreacion, DateTime.SpecifyKind(desde.Value.Date, DateTimeKind.Utc));
            }
            if (hasta.HasValue)
            {
                filtro &= fb.Lt(r => r.fechaCreacion, DateTime.SpecifyKind(hasta.Value.Date.AddDays(1), DateTimeKind.Utc));
            }
            if (!string.IsNullOrWhiteSpace(usuario))
            {
                var t = usuario.Trim().ToUpper();
                var ids = await _userManager.Users
                    .Where(u => (u.UserName != null && u.UserName.ToUpper().Contains(t))
                             || (u.Email != null && u.Email.ToUpper().Contains(t))
                             || (u.Nombres != null && u.Nombres.ToUpper().Contains(t))
                             || (u.Apellidos != null && u.Apellidos.ToUpper().Contains(t)))
                    .Select(u => u.Id)
                    .ToListAsync();
                filtro &= fb.In(r => r.usuarioId, ids);
            }

            var reservas = await _db.Reservas.Find(filtro).SortByDescending(r => r.fechaCreacion).Limit(200).ToListAsync();
            await CompletarAsync(reservas);
            await CargarEstadosAsync(estado);

            ViewBag.Codigo = codigo;
            ViewBag.Usuario = usuario;
            ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
            ViewBag.Hasta = hasta?.ToString("yyyy-MM-dd");
            return View(reservas);
        }

        // ============================================================
        // Apoyo
        // ============================================================
        private async Task CargarEstadosAsync(string? seleccionado)
        {
            var estados = await _db.Catalogos.Find(c => c.tipo == "EstadoReserva").ToListAsync();
            ViewBag.Estados = new SelectList(estados.OrderBy(e => e.codigo), "codigo", "descripcion", seleccionado);
        }

        // Carga asignaciones, vuelos, pasajeros, compra y titular de cada reserva (sin N+1)
        private async Task CompletarAsync(List<Reserva> reservas, bool conTitularIndividual = false)
        {
            if (reservas.Count == 0)
            {
                return;
            }

            var reservaIds = reservas.Select(r => r._id).ToList();
            var asignaciones = await _db.Asignaciones.Find(a => reservaIds.Contains(a.reservaId)).ToListAsync();

            var pasajeroIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();
            var pasajeros = pasajeroIds.Count == 0
                ? new Dictionary<string, Pasajero>()
                : (await _db.Pasajeros.Find(p => pasajeroIds.Contains(p._id)).ToListAsync()).ToDictionary(p => p._id);

            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count == 0
                ? new Dictionary<string, Vuelo>()
                : (await _db.Vuelos.Find(v => vueloIds.Contains(v._id)).ToListAsync()).ToDictionary(v => v._id);

            var aeronaveIds = vuelos.Values.Where(v => v.aeronave != null).Select(v => v.aeronave!.aeronaveId).Distinct().ToList();
            var aeronaves = aeronaveIds.Count == 0
                ? new Dictionary<string, Aeronave>()
                : (await _db.Aeronaves.Find(a => aeronaveIds.Contains(a._id)).ToListAsync()).ToDictionary(a => a._id);

            var compras = (await _db.Compras.Find(c => reservaIds.Contains(c.reservaId)).ToListAsync())
                .GroupBy(c => c.reservaId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.fechaCompra).First());

            Dictionary<string, string> titulares = new();
            if (conTitularIndividual)
            {
                var titular = await _userManager.FindByIdAsync(reservas[0].usuarioId);
                if (titular != null)
                {
                    titulares[titular.Id] = NombreUsuario(titular);
                }
            }
            else
            {
                var usuarioIds = reservas.Select(r => r.usuarioId).Distinct().ToList();
                var usuarios = await _userManager.Users.Where(u => usuarioIds.Contains(u.Id)).ToListAsync();
                titulares = usuarios.ToDictionary(u => u.Id, NombreUsuario);
            }

            foreach (var a in asignaciones)
            {
                if (pasajeros.TryGetValue(a.pasajeroId, out var p))
                {
                    a.PasajeroTexto = p.NombreCompleto + " (" + p.numeroDocumento + ")";
                }
                if (vuelos.TryGetValue(a.vueloId, out var v))
                {
                    a.VueloTexto = "VIP" + v.idSql.ToString("D5");
                    a.RutaTexto = v.RutaTexto;
                    a.HorarioTexto = v.FechaTexto + " " + v.HorarioTexto;
                    if (v.aeronave != null && aeronaves.TryGetValue(v.aeronave.aeronaveId, out var aero))
                    {
                        a.CodigoAsiento = aero.asientos.FirstOrDefault(s => s.numeroAsiento == a.numeroAsiento)?.codigo;
                    }
                }
            }

            foreach (var r in reservas)
            {
                r.Asignaciones = asignaciones.Where(a => a.reservaId == r._id)
                    .OrderBy(a => a.vueloId).ThenBy(a => a.numeroAsiento).ToList();
                r.Vuelos = r.Asignaciones.Select(a => a.vueloId).Distinct()
                    .Where(vuelos.ContainsKey).Select(id => vuelos[id])
                    .OrderBy(v => v.SalidaProgramadaUtc).ToList();
                r.Compra = compras.GetValueOrDefault(r._id);
                r.TitularNombre = titulares.GetValueOrDefault(r.usuarioId, "(usuario no disponible)");
                r.MotivoNoCancelable = r.CalcularMotivoNoCancelable(r.Asignaciones, r.Vuelos);
            }
        }

        private static string NombreUsuario(ApplicationUser u)
        {
            var nombre = ((u.Nombres ?? "") + " " + (u.Apellidos ?? "")).Trim();
            return nombre.Length == 0 ? (u.UserName ?? u.Email ?? "") : nombre + " (" + u.UserName + ")";
        }
    }
}
