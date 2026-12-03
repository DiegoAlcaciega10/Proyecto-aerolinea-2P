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
    [Authorize(Roles = "Superusuario,Administrador")]
    public class ItinerariosController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public ItinerariosController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Itinerarios
        public async Task<IActionResult> Index()
        {
            var itinerarios = await _context.Itinerarios
                .Find(Builders<Itinerario>.Filter.Empty)
                .SortBy(i => i.referencia)
                .ToListAsync();
            return View(itinerarios);
        }

        // GET: Itinerarios/Details/5  (RF-052: tramos en orden con ruta, fecha y horario)
        public async Task<IActionResult> Details(string id)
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
            ViewData["Vuelos"] = vuelos.ToDictionary(v => v._id, v => v);

            return View(itinerario);
        }

        // GET: Itinerarios/Create
        public async Task<IActionResult> Create()
        {
            var form = new Itinerario { estado = "ACTIVO", vueloIds = new List<string?>() };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Itinerarios/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("referencia,nombre,estado,vueloIds")] Itinerario form)
        {
            List<Vuelo>? vuelos = null;
            if (ModelState.IsValid)
            {
                vuelos = await ValidarAsync(form, null);
            }

            if (!ModelState.IsValid || vuelos == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var siguienteTramo = await SiguienteIdTramoAsync();
                var itinerario = new Itinerario
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_context.Itinerarios),
                    referencia = form.referencia,
                    nombre = form.nombre,
                    estado = form.estado,
                    tramos = vuelos.Select((v, i) => new TramoItinerario
                    {
                        idSql = siguienteTramo + i, // maximo global + 1
                        orden = i + 1,
                        vueloId = v._id
                    }).ToList()
                };

                await _context.Itinerarios.InsertOneAsync(itinerario);
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Itinerarios/Edit/5
        public async Task<IActionResult> Edit(string id)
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

            itinerario.vueloIds = itinerario.tramos.OrderBy(t => t.orden).Select(t => (string?)t.vueloId).ToList();
            await CargarListasAsync(itinerario);
            return View(itinerario);
        }

        // POST: Itinerarios/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("_id,referencia,nombre,estado,vueloIds")] Itinerario form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            List<Vuelo>? vuelos = null;
            if (ModelState.IsValid)
            {
                vuelos = await ValidarAsync(form, original);
            }

            if (!ModelState.IsValid || vuelos == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var siguienteTramo = await SiguienteIdTramoAsync();
                var tramos = new List<TramoItinerario>();
                for (int i = 0; i < vuelos.Count; i++)
                {
                    // Un vuelo que ya estaba conserva el idSql de su tramo; uno nuevo toma maximo global + 1
                    var previo = original.tramos.FirstOrDefault(t => t.vueloId == vuelos[i]._id);
                    tramos.Add(new TramoItinerario
                    {
                        idSql = previo?.idSql ?? siguienteTramo++,
                        orden = i + 1,
                        vueloId = vuelos[i]._id
                    });
                }

                var itinerario = new Itinerario
                {
                    _id = original._id,
                    idSql = original.idSql,
                    referencia = form.referencia,
                    nombre = form.nombre,
                    estado = form.estado,
                    tramos = tramos
                };

                var resultado = await _context.Itinerarios.ReplaceOneAsync(i => i._id == id, itinerario);
                if (resultado.MatchedCount == 0)
                {
                    return NotFound();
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

        // GET: Itinerarios/Delete/5
        public async Task<IActionResult> Delete(string id)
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

            return View(itinerario);
        }

        // POST: Itinerarios/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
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

            // Mongo no tiene claves foraneas: se bloquea si algun vuelo del itinerario tiene asignaciones activas
            var idsVuelos = itinerario.tramos.Select(t => t.vueloId).Distinct().ToList();
            if (idsVuelos.Count > 0)
            {
                var activas = await _context.ObtenerAsignacionesQueOcupanAsync(
                    Builders<Asignacion>.Filter.In(a => a.vueloId, idsVuelos));
                if (activas.Count > 0)
                {
                    ModelState.AddModelError("", "No se puede eliminar: algún vuelo del itinerario tiene asignaciones de asiento activas.");
                    return View("Delete", itinerario);
                }
            }

            await _context.Itinerarios.DeleteOneAsync(i => i._id == id);
            return RedirectToAction(nameof(Index));
        }

        // ======================= METODOS DE APOYO =======================

        // Lista de vuelos futuros (mas los que el itinerario ya usa) y estados del catalogo
        private async Task CargarListasAsync(Itinerario form)
        {
            var hoy = DateTime.SpecifyKind(ServicioReservas.AhoraEcuador.Date, DateTimeKind.Utc);
            var elegidos = (form.vueloIds ?? new List<string?>()).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).ToList();
            var elegidosValidos = elegidos.Where(v => ObjectId.TryParse(v, out _)).ToList();

            var filtro = Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, hoy);
            if (elegidosValidos.Count > 0)
            {
                filtro |= Builders<Vuelo>.Filter.In(v => v._id, elegidosValidos);
            }

            var vuelos = await _context.Vuelos.Find(filtro).SortBy(v => v.fechaOperacion).ToListAsync();
            ViewData["Vuelos"] = vuelos
                .OrderBy(v => v.fechaOperacion).ThenBy(v => v.frecuencia.horaSalida)
                .Select(v => new SelectListItem
                {
                    Value = v._id,
                    Text = v.ruta.origen.codigoIATA + " → " + v.ruta.destino.codigoIATA + " · "
                           + v.fechaOperacion.ToString("dd/MM/yyyy") + " "
                           + Hora(v.frecuencia.horaSalida) + "-" + Hora(v.frecuencia.horaLlegada)
                           + (v.estado == "CANCELADO" ? " (cancelado)" : "")
                }).ToList();

            var estados = await _context.Catalogos.Find(c => c.tipo == "EstadoItinerario").SortBy(c => c.descripcion).ToListAsync();
            ViewData["Estados"] = new SelectList(estados, "codigo", "descripcion", form.estado);
        }

        // Valida referencia unica, estado, vuelos y continuidad (PU-03). Devuelve los vuelos en orden.
        private async Task<List<Vuelo>?> ValidarAsync(Itinerario form, Itinerario? original)
        {
            var filtroRef = Builders<Itinerario>.Filter.Eq(i => i.referencia, form.referencia);
            if (original != null)
            {
                filtroRef &= Builders<Itinerario>.Filter.Ne(i => i._id, original._id);
            }
            if (await _context.Itinerarios.Find(filtroRef).AnyAsync())
            {
                ModelState.AddModelError(nameof(Itinerario.referencia), "Ya existe un itinerario con esa referencia.");
            }

            if (!await _context.Catalogos.Find(c => c.tipo == "EstadoItinerario" && c.codigo == form.estado).AnyAsync())
            {
                ModelState.AddModelError(nameof(Itinerario.estado), "Seleccione un estado válido.");
            }

            var ids = (form.vueloIds ?? new List<string?>())
                .Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).ToList();

            if (ids.Count == 0)
            {
                ModelState.AddModelError(nameof(Itinerario.vueloIds), "Seleccione al menos un vuelo para el itinerario.");
                return null;
            }
            if (ids.Any(v => !ObjectId.TryParse(v, out _)))
            {
                ModelState.AddModelError(nameof(Itinerario.vueloIds), "Hay un vuelo seleccionado que no es válido.");
                return null;
            }
            if (ids.Distinct().Count() != ids.Count)
            {
                ModelState.AddModelError(nameof(Itinerario.vueloIds), "Un vuelo no puede repetirse en el itinerario.");
                return null;
            }

            var encontrados = await _context.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync();
            if (encontrados.Count != ids.Count)
            {
                ModelState.AddModelError(nameof(Itinerario.vueloIds), "Algún vuelo seleccionado ya no existe.");
                return null;
            }

            var ordenados = ids.Select(id => encontrados.First(v => v._id == id)).ToList();

            // Continuidad (PU-03): destino del tramo i == origen del tramo i+1 y salida >= llegada + 60 min
            for (int i = 0; i < ordenados.Count - 1; i++)
            {
                var actual = ordenados[i];
                var siguiente = ordenados[i + 1];

                if (actual.ruta.destino.aeropuertoId != siguiente.ruta.origen.aeropuertoId)
                {
                    ModelState.AddModelError(nameof(Itinerario.vueloIds),
                        $"Tramo {i + 1} → {i + 2}: el destino ({actual.ruta.destino.codigoIATA}) no coincide con el origen del siguiente ({siguiente.ruta.origen.codigoIATA}).");
                }
                else
                {
                    // Misma regla de conexion (UTC, minimo 60 min) que usa la reserva de itinerarios
                    var motivo = ServicioReservas.MotivoConexion(new List<Vuelo> { actual, siguiente });
                    if (motivo != null)
                    {
                        ModelState.AddModelError(nameof(Itinerario.vueloIds), $"Tramo {i + 1} → {i + 2}: {motivo}");
                    }
                }
            }

            return ModelState.IsValid ? ordenados : null;
        }

        // idSql de tramo = maximo de todos los tramos de todos los itinerarios + 1
        private async Task<int> SiguienteIdTramoAsync()
        {
            var itinerarios = await _context.Itinerarios.Find(Builders<Itinerario>.Filter.Empty).ToListAsync();
            return itinerarios.SelectMany(i => i.tramos).Select(t => t.idSql).DefaultIfEmpty(0).Max() + 1;
        }

        private static string Hora(string hora) => hora.Length >= 5 ? hora.Substring(0, 5) : hora;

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
    }
}
