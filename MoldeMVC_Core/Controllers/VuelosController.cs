using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // MOD-02 (consulta de itinerarios) y MOD-03 (flota/disponibilidad).
    // Las acciones de consulta (Buscar, Resultados, Disponibilidad, Itinerario) son publicas
    // (el filtro RedirectTo las deja pasar). El CRUD y Conflictos son solo de administracion.
    public class VuelosController : Controller
    {
        private const string RolesAdmin = "Superusuario,Administrador";
        private const int MaxPasajeros = 7;
        private const int CapacidadMaxima = 7; // RT-01

        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _servicio;
        private static readonly string[] Dias = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };
        private static readonly string[] EstadosVendibles = { "PROGRAMADO", "CONFIRMADO" };

        public VuelosController(AerolineaMongoContext context, ServicioReservas servicio)
        {
            _context = context;
            _servicio = servicio;
        }

        // ======================= LISTAR Y DETALLE (administracion) =======================

        // GET: Vuelos
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Index(DateTime? fecha, string? rutaId, string? estado)
        {
            var filtro = Builders<Vuelo>.Filter.Empty;
            if (fecha.HasValue)
            {
                var f = DateTime.SpecifyKind(fecha.Value.Date, DateTimeKind.Utc);
                filtro &= Builders<Vuelo>.Filter.Eq(v => v.fechaOperacion, f);
            }
            if (!string.IsNullOrEmpty(rutaId) && ObjectId.TryParse(rutaId, out _))
            {
                filtro &= Builders<Vuelo>.Filter.Eq(v => v.ruta.rutaId, rutaId);
            }
            if (!string.IsNullOrEmpty(estado))
            {
                filtro &= Builders<Vuelo>.Filter.Eq(v => v.estado, estado);
            }

            var vuelos = await _context.Vuelos.Find(filtro).SortBy(v => v.fechaOperacion).ToListAsync();
            var asignaciones = await _context.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Empty);
            Vuelo.CalcularOcupacion(vuelos, asignaciones);

            var rutas = await _context.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            ViewData["Rutas"] = new SelectList(
                rutas.OrderBy(r => r.origen.codigoIATA).ThenBy(r => r.destino.codigoIATA)
                     .Select(r => new { Id = r._id, Texto = r.origen.codigoIATA + " → " + r.destino.codigoIATA }),
                "Id", "Texto", rutaId);
            var estados = await _context.Catalogos.Find(c => c.tipo == "EstadoVuelo").SortBy(c => c.descripcion).ToListAsync();
            ViewData["Estados"] = new SelectList(estados, "codigo", "descripcion", estado);
            ViewData["Fecha"] = fecha?.ToString("yyyy-MM-dd");

            return View(vuelos);
        }

        // GET: Vuelos/Details/5
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            await CargarMapaAsync(vuelo);
            return View(vuelo);
        }

        // ======================= CREAR =======================

        // GET: Vuelos/Create
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Create()
        {
            var form = new Vuelo { fechaOperacion = HoyEcuador(), estado = "PROGRAMADO" };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Vuelos/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Create([Bind("frecuenciaIdSql,fechaOperacion,aeronaveId,estado")] Vuelo form)
        {
            Vuelo? vuelo = null;
            if (ModelState.IsValid)
            {
                vuelo = await ArmarVueloAsync(form, null);
            }

            if (!ModelState.IsValid || vuelo == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                vuelo.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_context.Vuelos);
                await _context.Vuelos.InsertOneAsync(vuelo);
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // ======================= EDITAR =======================

        // GET: Vuelos/Edit/5
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            vuelo.frecuenciaIdSql = vuelo.frecuencia.idSql;
            vuelo.aeronaveId = vuelo.aeronave?.aeronaveId;
            vuelo.fechaOperacion = vuelo.fechaOperacion.Date;

            await CargarListasAsync(vuelo);
            return View(vuelo);
        }

        // POST: Vuelos/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Edit(string id, [Bind("_id,frecuenciaIdSql,fechaOperacion,aeronaveId,estado")] Vuelo form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            Vuelo? vuelo = null;
            if (ModelState.IsValid)
            {
                vuelo = await ArmarVueloAsync(form, original);
            }

            if (!ModelState.IsValid || vuelo == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var resultado = await _context.Vuelos.ReplaceOneAsync(v => v._id == id, vuelo);
                if (resultado.MatchedCount == 0)
                {
                    return NotFound();
                }

                // Cancelacion por la aerolinea: se cancelan las reservas con asientos que ocupan inventario
                if (vuelo.estado == "CANCELADO" && original.estado != "CANCELADO")
                {
                    var ocupan = await _context.ObtenerAsignacionesQueOcupanAsync(
                        Builders<Asignacion>.Filter.Eq(a => a.vueloId, id));
                    var reservaIds = ocupan.Select(a => a.reservaId).Distinct().ToList();
                    int canceladas = 0, fallidas = 0;
                    foreach (var reservaId in reservaIds)
                    {
                        var error = await _servicio.CancelarReservaAsync(reservaId, User,
                            "Cancelación por la aerolínea: el vuelo fue cancelado.", porAerolinea: true);
                        if (error == null) canceladas++; else fallidas++;
                    }
                    TempData["Mensaje"] = $"Vuelo cancelado. Se cancelaron {canceladas} reserva(s) afectada(s)."
                        + (fallidas > 0 ? $" {fallidas} reserva(s) no pudieron cancelarse automáticamente; revíselas." : "");
                }
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // ======================= ELIMINAR =======================

        // GET: Vuelos/Delete/5
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            return View(vuelo);
        }

        // POST: Vuelos/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            // Mongo no tiene claves foraneas: revisamos las referencias a mano
            var tieneAsignaciones = await TieneAsignacionesAsync(id);
            var enItinerario = await _context.Itinerarios
                .Find(Builders<Itinerario>.Filter.ElemMatch(i => i.tramos, t => t.vueloId == id))
                .AnyAsync();

            if (tieneAsignaciones || enItinerario)
            {
                ModelState.AddModelError("", "No se puede eliminar: el vuelo tiene asientos asignados o forma parte de un itinerario.");
                return View("Delete", vuelo);
            }

            await _context.Vuelos.DeleteOneAsync(v => v._id == id);
            return RedirectToAction(nameof(Index));
        }

        // ======================= CONSULTA PUBLICA (pantallas 5, 6, 7) =======================

        // GET: Vuelos/Buscar (pantalla 5)
        public async Task<IActionResult> Buscar(string? origenId, string? destinoId, DateTime? fecha, int pasajeros = 1)
        {
            await CargarBusquedaAsync(origenId, destinoId, fecha, pasajeros);
            return View();
        }

        // GET: Vuelos/Resultados (pantalla 6). Valida en servidor (RF-051)
        public async Task<IActionResult> Resultados(string? origenId, string? destinoId, DateTime? fecha, int pasajeros = 1, bool flexible = false)
        {
            var hoy = HoyEcuador();

            if (string.IsNullOrEmpty(origenId) || !ObjectId.TryParse(origenId, out _))
                ModelState.AddModelError("origenId", "Seleccione el origen.");
            if (string.IsNullOrEmpty(destinoId) || !ObjectId.TryParse(destinoId, out _))
                ModelState.AddModelError("destinoId", "Seleccione el destino.");
            if (!string.IsNullOrEmpty(origenId) && origenId == destinoId)
                ModelState.AddModelError("destinoId", "El destino debe ser distinto del origen.");
            if (!fecha.HasValue)
                ModelState.AddModelError("fecha", "Seleccione una fecha de salida válida.");
            else if (fecha.Value.Date < hoy.Date)
                ModelState.AddModelError("fecha", "La fecha de salida no puede ser anterior a hoy.");
            if (pasajeros < 1 || pasajeros > MaxPasajeros)
                ModelState.AddModelError("pasajeros", "El número de pasajeros debe estar entre 1 y 7.");

            if (!ModelState.IsValid)
            {
                await CargarBusquedaAsync(origenId, destinoId, fecha, pasajeros);
                return View("Buscar");
            }

            var dia = DateTime.SpecifyKind(fecha!.Value.Date, DateTimeKind.Utc);
            var desde = flexible ? dia.AddDays(-3) : dia;
            if (desde < hoy) desde = hoy;
            var hasta = flexible ? dia.AddDays(3) : dia;

            // Vuelos directos: origen/destino, rango de fechas, estado vendible, con aeronave y desde hoy
            var filtro = Builders<Vuelo>.Filter.Eq(v => v.ruta.origen.aeropuertoId, origenId)
                       & Builders<Vuelo>.Filter.Eq(v => v.ruta.destino.aeropuertoId, destinoId)
                       & Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, desde)
                       & Builders<Vuelo>.Filter.Lte(v => v.fechaOperacion, hasta)
                       & Builders<Vuelo>.Filter.In(v => v.estado, EstadosVendibles)
                       & Builders<Vuelo>.Filter.Ne(v => v.aeronave, null);
            var ahoraUtc = DateTime.UtcNow;
            var vuelos = (await _context.Vuelos.Find(filtro).ToListAsync())
                .Where(v => ServicioReservas.SalidaUtc(v) > ahoraUtc)
                .OrderBy(v => v.fechaOperacion).ThenBy(v => v.frecuencia.horaSalida).ToList();

            // Itinerarios activos (con escalas): primer tramo sale del origen, ultimo llega al destino
            var itinerarios = await _context.Itinerarios.Find(i => i.estado == "ACTIVO").ToListAsync();
            var idsTramos = itinerarios.SelectMany(i => i.tramos).Select(t => t.vueloId).Distinct().ToList();
            var vuelosTramos = idsTramos.Count == 0
                ? new List<Vuelo>()
                : await _context.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, idsTramos)).ToListAsync();
            var porId = vuelosTramos.ToDictionary(v => v._id);

            var opciones = new List<(Itinerario Itinerario, List<Vuelo> Vuelos)>();
            foreach (var it in itinerarios)
            {
                var tramos = it.tramos.OrderBy(t => t.orden).ToList();
                if (tramos.Count < 2 || tramos.Any(t => !porId.ContainsKey(t.vueloId))) continue;
                var vs = tramos.Select(t => porId[t.vueloId]).ToList();
                if (vs.First().ruta.origen.aeropuertoId != origenId) continue;
                if (vs.Last().ruta.destino.aeropuertoId != destinoId) continue;
                if (vs.First().fechaOperacion < desde || vs.First().fechaOperacion > hasta) continue;
                if (vs.Any(v => !EstadosVendibles.Contains(v.estado) || v.aeronave == null)) continue;
                if (ServicioReservas.SalidaUtc(vs.First()) <= ahoraUtc) continue;
                opciones.Add((it, vs));
            }

            // Ocupacion de todos los vuelos mostrados
            var todos = vuelos.Concat(opciones.SelectMany(o => o.Vuelos)).GroupBy(v => v._id).Select(g => g.First()).ToList();
            var ids = todos.Select(v => v._id).ToList();
            var asignaciones = ids.Count == 0
                ? new List<Asignacion>()
                : await _context.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.In(a => a.vueloId, ids));
            foreach (var v in vuelos.Concat(opciones.SelectMany(o => o.Vuelos)))
            {
                v.AsientosOcupados = asignaciones.Count(a => a.vueloId == v._id);
            }

            var aero = await _context.Aeropuertos
                .Find(Builders<Aeropuerto>.Filter.In(a => a._id, new[] { origenId!, destinoId! })).ToListAsync();
            var oAero = aero.FirstOrDefault(a => a._id == origenId);
            var dAero = aero.FirstOrDefault(a => a._id == destinoId);
            ViewData["OrigenTexto"] = oAero == null ? "Origen" : oAero.localidad + " (" + oAero.codigoIATA + ")";
            ViewData["DestinoTexto"] = dAero == null ? "Destino" : dAero.localidad + " (" + dAero.codigoIATA + ")";

            ViewData["OrigenId"] = origenId;
            ViewData["DestinoId"] = destinoId;
            ViewData["Fecha"] = dia;
            ViewData["Pasajeros"] = pasajeros;
            ViewData["Flexible"] = flexible;
            ViewData["Itinerarios"] = opciones;
            return View(vuelos);
        }

        // GET: Vuelos/Disponibilidad/5 (pantalla 7)
        public async Task<IActionResult> Disponibilidad(string id, int pasajeros = 1)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var vuelo = await _context.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return NotFound();
            }

            await CargarMapaAsync(vuelo);
            ViewData["Pasajeros"] = Math.Clamp(pasajeros, 1, MaxPasajeros);
            ViewData["Hora"] = ServicioReservas.AhoraEcuador;
            return View(vuelo);
        }

        // GET: Vuelos/Itinerario/5 (id del Itinerario). RF-010, RF-012, RF-052
        public async Task<IActionResult> Itinerario(string id, int pasajeros = 1)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var itinerario = await _context.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();
            if (itinerario == null)
            {
                return NotFound();
            }

            var ids = itinerario.tramos.Select(t => t.vueloId).Distinct().ToList();
            var vuelos = ids.Count == 0
                ? new List<Vuelo>()
                : await _context.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync();
            var asignaciones = ids.Count == 0
                ? new List<Asignacion>()
                : await _context.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.In(a => a.vueloId, ids));
            Vuelo.CalcularOcupacion(vuelos, asignaciones);

            var porId = vuelos.ToDictionary(v => v._id);
            ViewData["Vuelos"] = itinerario.tramos.OrderBy(t => t.orden)
                .Where(t => porId.ContainsKey(t.vueloId))
                .Select(t => porId[t.vueloId]).ToList();
            ViewData["Pasajeros"] = Math.Clamp(pasajeros, 1, MaxPasajeros);
            return View(itinerario);
        }

        // GET: Vuelos/Conflictos
        [Authorize(Roles = RolesAdmin)]
        public async Task<IActionResult> Conflictos()
        {
            var hoy = HoyEcuador();
            var vuelos = await _context.Vuelos
                .Find(Builders<Vuelo>.Filter.Ne(v => v.estado, "CANCELADO") & Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, hoy.AddDays(-7)))
                .ToListAsync();

            var filas = new List<string[]>();
            string Desc(Vuelo v) => v.RutaTexto + " · " + v.DiaTexto + " " + v.FechaTexto + " · " + v.HorarioTexto;

            // 1. Aeronave con intervalos solapados (dia anterior, mismo dia o siguiente; comparacion en UTC)
            foreach (var grupo in vuelos.Where(v => v.aeronave != null).GroupBy(v => v.aeronave!.aeronaveId))
            {
                var lista = grupo.OrderBy(v => ServicioReservas.SalidaUtc(v)).ToList();
                for (int i = 0; i < lista.Count; i++)
                    for (int j = i + 1; j < lista.Count; j++)
                    {
                        if (Math.Abs((lista[j].fechaOperacion.Date - lista[i].fechaOperacion.Date).TotalDays) > 1) continue;
                        if (ServicioReservas.SalidaUtc(lista[i]) < ServicioReservas.Llegada(lista[j]) &&
                            ServicioReservas.SalidaUtc(lista[j]) < ServicioReservas.Llegada(lista[i]))
                        {
                            filas.Add(new[] { "Aeronave con horarios solapados", Desc(lista[i]), lista[i].aeronave!.matricula + " también opera " + Desc(lista[j]) });
                        }
                    }
            }

            // 2. Vuelos futuros sin aeronave asignada
            foreach (var v in vuelos.Where(v => v.aeronave == null && v.fechaOperacion >= hoy).OrderBy(v => v.fechaOperacion))
            {
                filas.Add(new[] { "Vuelo sin aeronave", Desc(v), "Asigne una aeronave disponible." });
            }

            // 3. Vuelos en dia no autorizado por su frecuencia
            foreach (var v in vuelos.OrderBy(v => v.fechaOperacion))
            {
                int dia = ((int)v.fechaOperacion.DayOfWeek + 6) % 7 + 1;
                if (dia != v.frecuencia.diaSemana)
                {
                    filas.Add(new[] { "Día no autorizado", Desc(v), "La fecha cae " + Dias[dia] + " y la frecuencia opera los " + Dias[v.frecuencia.diaSemana] + "." });
                }
            }

            return View(filas);
        }

        // ======================= METODOS DE APOYO =======================

        // Carga el mapa de asientos con estado visual segun el catalogo EstadoAsignacion
        private async Task CargarMapaAsync(Vuelo vuelo)
        {
            var asignaciones = await _context.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.Eq(a => a.vueloId, vuelo._id));

            Aeronave? aeronave = null;
            if (vuelo.aeronave != null)
            {
                aeronave = await _context.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            }

            var estados = await _context.Catalogos.Find(c => c.tipo == "EstadoAsignacion").ToListAsync();
            vuelo.CalcularAsientosConEstado(aeronave, asignaciones, estados);
        }

        // Selects de aeropuertos con rutas activas para Buscar
        private async Task CargarBusquedaAsync(string? origenId, string? destinoId, DateTime? fecha, int pasajeros)
        {
            var rutas = await _context.Rutas.Find(r => r.activa).ToListAsync();
            var aeropuertos = rutas
                .SelectMany(r => new[] { r.origen, r.destino })
                .GroupBy(a => a.aeropuertoId).Select(g => g.First())
                .OrderBy(a => a.localidad)
                .Select(a => new { Id = a.aeropuertoId, Texto = a.localidad + " (" + a.codigoIATA + ")" })
                .ToList();
            ViewData["Origenes"] = new SelectList(aeropuertos, "Id", "Texto", origenId);
            ViewData["Destinos"] = new SelectList(aeropuertos, "Id", "Texto", destinoId);
            ViewData["Fecha"] = fecha?.ToString("yyyy-MM-dd");
            ViewData["Pasajeros"] = pasajeros < 1 || pasajeros > MaxPasajeros ? 1 : pasajeros;

            var lineas = rutas
                .SelectMany(r => r.frecuencias.Where(f => f.activa).Select(f => new { r, f }))
                .GroupBy(x => x.r.origen.codigoIATA + " → " + x.r.destino.codigoIATA)
                .Select(g => g.Key + ": " + string.Join(", ", g.Select(x => x.f.diaSemana).Distinct().OrderBy(d => d).Select(d => Dias[d])))
                .ToList();
            ViewData["DiasOperacion"] = lineas;
        }

        // Llena las listas desplegables: frecuencias (de rutas), aeronaves y estados (de catalogos)
        private async Task CargarListasAsync(Vuelo form)
        {
            var rutas = await _context.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            var frecuencias = rutas
                .SelectMany(r => r.frecuencias.Select(f => new { r, f }))
                .OrderBy(x => x.f.diaSemana).ThenBy(x => x.f.horaSalida)
                .Select(x => new
                {
                    Id = x.f.idSql,
                    Texto = x.r.origen.codigoIATA + " → " + x.r.destino.codigoIATA + " · " + Dias[x.f.diaSemana]
                            + " · " + Hora(x.f.horaSalida) + " - " + Hora(x.f.horaLlegada)
                            + (x.f.activa && x.r.activa ? "" : " (inactiva)")
                });
            ViewData["Frecuencias"] = new SelectList(frecuencias, "Id", "Texto", form.frecuenciaIdSql);

            var aeronaves = await _context.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.matricula).ToListAsync();
            ViewData["Aeronaves"] = new SelectList(
                aeronaves.Select(a => new
                {
                    Id = a._id,
                    Texto = a.matricula + " · " + a.modelo.fabricante + " " + a.modelo.nombre
                            + (a.estado == "DISPONIBLE" ? "" : " (no disponible)")
                }),
                "Id", "Texto", form.aeronaveId);

            var estados = await _context.Catalogos.Find(c => c.tipo == "EstadoVuelo").SortBy(c => c.descripcion).ToListAsync();
            ViewData["Estados"] = new SelectList(estados, "codigo", "descripcion", form.estado);
        }

        // Valida las reglas de negocio y arma el documento con los datos EMBEBIDOS
        private async Task<Vuelo?> ArmarVueloAsync(Vuelo form, Vuelo? original)
        {
            // 1. Ruta y frecuencia elegidas (la frecuencia vive embebida dentro de la ruta)
            var ruta = await _context.Rutas
                .Find(Builders<Ruta>.Filter.ElemMatch(r => r.frecuencias, f => f.idSql == form.frecuenciaIdSql))
                .FirstOrDefaultAsync();
            if (ruta == null)
            {
                ModelState.AddModelError(nameof(Vuelo.frecuenciaIdSql), "Seleccione una frecuencia válida.");
                return null;
            }
            var frecuencia = ruta.frecuencias.First(f => f.idSql == form.frecuenciaIdSql);

            // Fecha sin hora y en UTC, igual que los vuelos cargados por el script
            var fecha = DateTime.SpecifyKind(form.fechaOperacion.Date, DateTimeKind.Utc);

            // 2. RT-02 / RF-011: la fecha debe caer en el dia de la frecuencia (1 = lunes ... 7 = domingo)
            int dia = ((int)fecha.DayOfWeek + 6) % 7 + 1;
            if (dia != frecuencia.diaSemana)
            {
                ModelState.AddModelError(nameof(Vuelo.fechaOperacion),
                    $"La fecha cae {Dias[dia]}, pero esta frecuencia opera los {Dias[frecuencia.diaSemana]}.");
            }

            // 3. Los vuelos nuevos solo sobre rutas y frecuencias activas
            if (original == null && (!frecuencia.activa || !ruta.activa))
            {
                ModelState.AddModelError(nameof(Vuelo.frecuenciaIdSql), "La ruta o la frecuencia está inactiva.");
            }

            // 4. El estado debe existir en el catalogo
            var estadoValido = await _context.Catalogos
                .Find(c => c.tipo == "EstadoVuelo" && c.codigo == form.estado)
                .AnyAsync();
            if (!estadoValido)
            {
                ModelState.AddModelError(nameof(Vuelo.estado), "Seleccione un estado válido.");
            }

            // 5. No se repite la misma frecuencia en la misma fecha
            var filtroDuplicado = Builders<Vuelo>.Filter.Eq(v => v.frecuencia.idSql, frecuencia.idSql)
                                & Builders<Vuelo>.Filter.Eq(v => v.fechaOperacion, fecha);
            if (original != null)
            {
                filtroDuplicado &= Builders<Vuelo>.Filter.Ne(v => v._id, original._id);
            }
            if (await _context.Vuelos.Find(filtroDuplicado).AnyAsync())
            {
                ModelState.AddModelError(nameof(Vuelo.fechaOperacion), "Ya existe un vuelo de esta frecuencia en esa fecha.");
            }

            // 6. Aeronave (opcional): RF-020 disponible, RT-01 capacidad <= 7, RT-03/RF-019/RF-047 sin horarios cruzados
            Aeronave? aeronave = null;
            if (!string.IsNullOrEmpty(form.aeronaveId))
            {
                if (ObjectId.TryParse(form.aeronaveId, out _))
                {
                    aeronave = await _context.Aeronaves.Find(a => a._id == form.aeronaveId).FirstOrDefaultAsync();
                }

                if (aeronave == null)
                {
                    ModelState.AddModelError(nameof(Vuelo.aeronaveId), "Seleccione una aeronave válida.");
                }
                else
                {
                    bool cambiaAeronave = original?.aeronave?.aeronaveId != aeronave._id;
                    if (cambiaAeronave && aeronave.estado != "DISPONIBLE")
                    {
                        ModelState.AddModelError(nameof(Vuelo.aeronaveId), "La aeronave seleccionada no está disponible.");
                    }

                    if (aeronave.modelo.capacidadAsientos > CapacidadMaxima)
                    {
                        ModelState.AddModelError(nameof(Vuelo.aeronaveId), "La capacidad de la aeronave no puede superar los 7 asientos.");
                    }

                    if (form.estado != "CANCELADO")
                    {
                        // Vuelos de la aeronave del dia anterior, el mismo dia y el siguiente (comparacion en UTC)
                        var filtroCercanos = Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, aeronave._id)
                                           & Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, fecha.AddDays(-1))
                                           & Builders<Vuelo>.Filter.Lte(v => v.fechaOperacion, fecha.AddDays(1))
                                           & Builders<Vuelo>.Filter.Ne(v => v.estado, "CANCELADO");
                        if (original != null)
                        {
                            filtroCercanos &= Builders<Vuelo>.Filter.Ne(v => v._id, original._id);
                        }

                        var cercanos = await _context.Vuelos.Find(filtroCercanos).ToListAsync();
                        var candidato = new Vuelo
                        {
                            fechaOperacion = fecha,
                            frecuencia = new FrecuenciaVuelo { horaSalida = frecuencia.horaSalida, horaLlegada = frecuencia.horaLlegada }
                        };
                        var salida = ServicioReservas.SalidaUtc(candidato);
                        var llegada = ServicioReservas.Llegada(candidato);

                        var cruce = cercanos.FirstOrDefault(o =>
                            salida < ServicioReservas.Llegada(o) &&
                            ServicioReservas.SalidaUtc(o) < llegada);

                        if (cruce != null)
                        {
                            ModelState.AddModelError(nameof(Vuelo.aeronaveId),
                                $"La aeronave {aeronave.matricula} ya tiene el vuelo {cruce.RutaTexto} de {cruce.HorarioTexto} ese día.");
                        }
                    }
                }
            }

            // 7. Un vuelo con asientos asignados no cambia su programacion ni pierde la aeronave
            if (original != null)
            {
                bool cambiaProgramacion = original.frecuencia.idSql != frecuencia.idSql || original.fechaOperacion != fecha;
                bool quitaAeronave = original.aeronave != null && aeronave == null;

                if ((cambiaProgramacion || quitaAeronave) && await TieneAsignacionesAsync(original._id))
                {
                    ModelState.AddModelError("",
                        "El vuelo tiene asientos asignados: no se puede cambiar su frecuencia o fecha, ni quitarle la aeronave.");
                }

                // Cambio de aeronave con asientos asignados: todos deben existir en la nueva aeronave
                // (si el vuelo se cancela, sus reservas se cancelan y no aplica)
                if (aeronave != null && original.aeronave != null && original.aeronave.aeronaveId != aeronave._id
                    && form.estado != "CANCELADO")
                {
                    var ocupan = await _context.ObtenerAsignacionesQueOcupanAsync(
                        Builders<Asignacion>.Filter.Eq(a => a.vueloId, original._id));
                    var existentes = aeronave.asientos.Select(a => a.numeroAsiento).ToHashSet();
                    var faltan = ocupan.Select(a => a.numeroAsiento).Distinct().Where(n => !existentes.Contains(n)).OrderBy(n => n).ToList();
                    if (faltan.Count > 0)
                    {
                        ModelState.AddModelError(nameof(Vuelo.aeronaveId),
                            "La nueva aeronave no tiene los asientos ya asignados en este vuelo (" + string.Join(", ", faltan) + ").");
                    }
                }
            }

            if (!ModelState.IsValid)
            {
                return null;
            }

            // 8. Armar el documento: se COPIAN (embeben) los datos de la ruta, la frecuencia y la aeronave
            return new Vuelo
            {
                _id = original?._id ?? ObjectId.GenerateNewId().ToString(),
                idSql = original?.idSql ?? 0, // en Create se asigna antes de insertar
                fechaOperacion = fecha,
                estado = form.estado,
                ruta = new RutaVuelo
                {
                    rutaId = ruta._id,
                    tarifaReferencial = ruta.tarifaReferencial,
                    origen = ruta.origen,
                    destino = ruta.destino
                },
                frecuencia = new FrecuenciaVuelo
                {
                    idSql = frecuencia.idSql,
                    diaSemana = frecuencia.diaSemana,
                    horaSalida = frecuencia.horaSalida,
                    horaLlegada = frecuencia.horaLlegada
                },
                aeronave = aeronave == null ? null : new AeronaveVuelo
                {
                    aeronaveId = aeronave._id,
                    matricula = aeronave.matricula,
                    modelo = aeronave.modelo.nombre,
                    fabricante = aeronave.modelo.fabricante,
                    capacidadAsientos = aeronave.modelo.capacidadAsientos
                }
            };
        }

        // Solo cuentan las asignaciones que ocupan inventario (PENDIENTE, CONFIRMADA...)
        private async Task<bool> TieneAsignacionesAsync(string vueloId)
        {
            var ocupan = await _context.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.Eq(a => a.vueloId, vueloId));
            return ocupan.Count > 0;
        }

        // Traduce los rechazos de MongoDB ($jsonSchema e indices unicos) a un mensaje claro
        private string MensajeMongo(MongoWriteException ex)
        {
            // El detalle tecnico solo va al registro; el usuario recibe un mensaje funcional (RT-08)
            HttpContext.RequestServices.GetService<ILoggerFactory>()?.CreateLogger(GetType())
                .LogError(ex, "Error al escribir en la base de datos");
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "No se pudo guardar: ya existe un registro con esos datos.";
            if (ex.WriteError?.Code == 121)
                return "No se pudo guardar: los datos no cumplen el formato requerido.";
            return "Ocurrió un error al guardar. Inténtelo nuevamente.";
        }

        // "Hoy" en hora de Ecuador, como fecha sin hora en UTC (igual que fechaOperacion)
        private static DateTime HoyEcuador() => DateTime.SpecifyKind(ServicioReservas.AhoraEcuador.Date, DateTimeKind.Utc);

        private static string Hora(string hora) => hora.Length >= 5 ? hora.Substring(0, 5) : hora;
    }
}
