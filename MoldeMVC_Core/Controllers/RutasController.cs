using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Roles = "Superusuario,Administrador")]
    public class RutasController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public RutasController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Rutas
        public async Task<IActionResult> Index()
        {
            var rutas = await _context.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            return View(rutas.OrderBy(r => r.origen.codigoIATA).ThenBy(r => r.destino.codigoIATA).ToList());
        }

        // GET: Rutas/Details/5
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var ruta = await _context.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null)
            {
                return NotFound();
            }

            return View(ruta);
        }

        // GET: Rutas/Create
        public async Task<IActionResult> Create()
        {
            var form = new Ruta { activa = true };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Rutas/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("origenId,destinoId,tarifaReferencial,activa")] Ruta form)
        {
            Ruta? ruta = null;
            if (ModelState.IsValid)
            {
                ruta = await ArmarRutaAsync(form, null);
            }

            if (!ModelState.IsValid || ruta == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                ruta.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_context.Rutas);
                await _context.Rutas.InsertOneAsync(ruta);
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Rutas/Edit/5
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var ruta = await _context.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null)
            {
                return NotFound();
            }

            ruta.origenId = ruta.origen.aeropuertoId;
            ruta.destinoId = ruta.destino.aeropuertoId;

            await CargarListasAsync(ruta);
            return View(ruta);
        }

        // POST: Rutas/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("_id,origenId,destinoId,tarifaReferencial,activa")] Ruta form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            Ruta? ruta = null;
            if (ModelState.IsValid)
            {
                ruta = await ArmarRutaAsync(form, original);
            }

            if (ModelState.IsValid && ruta != null)
            {
                // Los vuelos llevan copiados origen y destino de la ruta: si ya hay vuelos no se cambian
                bool cambiaTramo = ruta.origen.aeropuertoId != original.origen.aeropuertoId
                                   || ruta.destino.aeropuertoId != original.destino.aeropuertoId;
                if (cambiaTramo && await _context.Vuelos.Find(v => v.ruta.rutaId == id).AnyAsync())
                {
                    ModelState.AddModelError("", "La ruta ya tiene vuelos: no se puede cambiar su origen ni su destino.");
                }
            }

            if (!ModelState.IsValid || ruta == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                // Las frecuencias embebidas se conservan
                ruta.frecuencias = original.frecuencias;
                var resultado = await _context.Rutas.ReplaceOneAsync(r => r._id == id, ruta);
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

        // GET: Rutas/Delete/5
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var ruta = await _context.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null)
            {
                return NotFound();
            }

            return View(ruta);
        }

        // POST: Rutas/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var ruta = await _context.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null)
            {
                return NotFound();
            }

            // Mongo no tiene claves foraneas: revisamos a mano si hay vuelos de esta ruta
            if (await _context.Vuelos.Find(v => v.ruta.rutaId == id).AnyAsync())
            {
                ModelState.AddModelError("", "No se puede eliminar: la ruta tiene vuelos programados.");
                return View("Delete", ruta);
            }

            await _context.Rutas.DeleteOneAsync(r => r._id == id);
            return RedirectToAction(nameof(Index));
        }

        // ======================= METODOS DE APOYO =======================

        private async Task CargarListasAsync(Ruta form)
        {
            var aeropuertos = await _context.Aeropuertos.Find(Builders<Aeropuerto>.Filter.Empty).SortBy(a => a.codigoIATA).ToListAsync();
            var items = aeropuertos.Select(a => new
            {
                Id = a._id,
                Texto = a.codigoIATA + " · " + a.nombre + " (" + a.localidad + ")" + (a.activo ? "" : " (inactivo)")
            }).ToList();
            ViewData["AeropuertosOrigen"] = new SelectList(items, "Id", "Texto", form.origenId);
            ViewData["AeropuertosDestino"] = new SelectList(items, "Id", "Texto", form.destinoId);
        }

        // Valida y arma el documento con origen y destino EMBEBIDOS (AeropuertoResumen)
        private async Task<Ruta?> ArmarRutaAsync(Ruta form, Ruta? original)
        {
            Aeropuerto? origen = null;
            Aeropuerto? destino = null;

            if (!string.IsNullOrEmpty(form.origenId) && ObjectId.TryParse(form.origenId, out _))
            {
                origen = await _context.Aeropuertos.Find(a => a._id == form.origenId).FirstOrDefaultAsync();
            }
            if (!string.IsNullOrEmpty(form.destinoId) && ObjectId.TryParse(form.destinoId, out _))
            {
                destino = await _context.Aeropuertos.Find(a => a._id == form.destinoId).FirstOrDefaultAsync();
            }

            if (origen == null)
            {
                ModelState.AddModelError(nameof(Ruta.origenId), "Seleccione un aeropuerto de origen válido.");
            }
            else if (!origen.activo && original?.origen.aeropuertoId != origen._id)
            {
                ModelState.AddModelError(nameof(Ruta.origenId), "El aeropuerto de origen está inactivo.");
            }

            if (destino == null)
            {
                ModelState.AddModelError(nameof(Ruta.destinoId), "Seleccione un aeropuerto de destino válido.");
            }
            else if (!destino.activo && original?.destino.aeropuertoId != destino._id)
            {
                ModelState.AddModelError(nameof(Ruta.destinoId), "El aeropuerto de destino está inactivo.");
            }

            if (origen != null && destino != null)
            {
                if (origen._id == destino._id)
                {
                    ModelState.AddModelError(nameof(Ruta.destinoId), "El origen y el destino deben ser distintos.");
                }
                else
                {
                    // No se repite el par origen-destino
                    var filtro = Builders<Ruta>.Filter.Eq(r => r.origen.aeropuertoId, origen._id)
                               & Builders<Ruta>.Filter.Eq(r => r.destino.aeropuertoId, destino._id);
                    if (original != null)
                    {
                        filtro &= Builders<Ruta>.Filter.Ne(r => r._id, original._id);
                    }
                    if (await _context.Rutas.Find(filtro).AnyAsync())
                    {
                        ModelState.AddModelError("", "Ya existe una ruta con ese origen y destino.");
                    }
                }
            }

            if (!ModelState.IsValid || origen == null || destino == null)
            {
                return null;
            }

            return new Ruta
            {
                _id = original?._id ?? ObjectId.GenerateNewId().ToString(),
                idSql = original?.idSql ?? 0, // en Create se asigna antes de insertar
                origen = Resumen(origen),
                destino = Resumen(destino),
                tarifaReferencial = form.tarifaReferencial,
                activa = form.activa,
                frecuencias = original?.frecuencias ?? new List<FrecuenciaRuta>()
            };
        }

        private static AeropuertoResumen Resumen(Aeropuerto a) => new AeropuertoResumen
        {
            aeropuertoId = a._id,
            codigoIATA = a.codigoIATA,
            nombre = a.nombre,
            localidad = a.localidad
        };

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
