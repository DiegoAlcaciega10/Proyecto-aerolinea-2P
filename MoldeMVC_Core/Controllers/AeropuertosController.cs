using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Roles = "Superusuario,Administrador")]
    public class AeropuertosController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public AeropuertosController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Aeropuertos
        public async Task<IActionResult> Index()
        {
            var aeropuertos = await _context.Aeropuertos
                .Find(Builders<Aeropuerto>.Filter.Empty)
                .SortBy(a => a.codigoIATA)
                .ToListAsync();
            return View(aeropuertos);
        }

        // GET: Aeropuertos/Details/5
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeropuerto = await _context.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null)
            {
                return NotFound();
            }

            return View(aeropuerto);
        }

        // GET: Aeropuertos/Create
        public IActionResult Create()
        {
            return View(new Aeropuerto { activo = true });
        }

        // POST: Aeropuertos/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("codigoIATA,nombre,localidad,activo")] Aeropuerto form)
        {
            if (ModelState.IsValid && await ExisteIataAsync(form.codigoIATA, null))
            {
                ModelState.AddModelError(nameof(Aeropuerto.codigoIATA), "Ya existe un aeropuerto con ese código IATA.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                form._id = ObjectId.GenerateNewId().ToString();
                form.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_context.Aeropuertos);
                await _context.Aeropuertos.InsertOneAsync(form);
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                return View(form);
            }
        }

        // GET: Aeropuertos/Edit/5
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeropuerto = await _context.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null)
            {
                return NotFound();
            }

            return View(aeropuerto);
        }

        // POST: Aeropuertos/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("_id,codigoIATA,nombre,localidad,activo")] Aeropuerto form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            if (ModelState.IsValid && await ExisteIataAsync(form.codigoIATA, id))
            {
                ModelState.AddModelError(nameof(Aeropuerto.codigoIATA), "Ya existe un aeropuerto con ese código IATA.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            form.idSql = original.idSql;

            try
            {
                var resultado = await _context.Aeropuertos.ReplaceOneAsync(a => a._id == id, form);
                if (resultado.MatchedCount == 0)
                {
                    return NotFound();
                }

                // CONTRAPARTIDA DE EMBEBER: rutas y vuelos llevan COPIADOS el codigoIATA, nombre y
                // localidad del aeropuerto. Si cambian aqui, hay que propagar el cambio a esas copias.
                if (original.codigoIATA != form.codigoIATA || original.nombre != form.nombre || original.localidad != form.localidad)
                {
                    await ActualizarCopiasEmbebidasAsync(form);
                }

                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                return View(form);
            }
        }

        // GET: Aeropuertos/Delete/5
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeropuerto = await _context.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null)
            {
                return NotFound();
            }

            return View(aeropuerto);
        }

        // POST: Aeropuertos/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeropuerto = await _context.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null)
            {
                return NotFound();
            }

            // Mongo no tiene claves foraneas: revisamos a mano si alguna ruta usa el aeropuerto
            var enRuta = await _context.Rutas
                .Find(Builders<Ruta>.Filter.Eq(r => r.origen.aeropuertoId, id)
                    | Builders<Ruta>.Filter.Eq(r => r.destino.aeropuertoId, id))
                .AnyAsync();

            if (enRuta)
            {
                ModelState.AddModelError("", "No se puede eliminar: el aeropuerto es origen o destino de una o más rutas.");
                return View("Delete", aeropuerto);
            }

            await _context.Aeropuertos.DeleteOneAsync(a => a._id == id);
            return RedirectToAction(nameof(Index));
        }

        // ======================= METODOS DE APOYO =======================

        private async Task<bool> ExisteIataAsync(string iata, string? excluirId)
        {
            var filtro = Builders<Aeropuerto>.Filter.Eq(a => a.codigoIATA, iata);
            if (excluirId != null)
            {
                filtro &= Builders<Aeropuerto>.Filter.Ne(a => a._id, excluirId);
            }
            return await _context.Aeropuertos.Find(filtro).AnyAsync();
        }

        // Actualiza las copias del aeropuerto dentro de rutas (origen/destino) y vuelos (ruta.origen/ruta.destino)
        private async Task ActualizarCopiasEmbebidasAsync(Aeropuerto a)
        {
            // Rutas donde es origen
            await _context.Rutas.UpdateManyAsync(
                Builders<Ruta>.Filter.Eq(r => r.origen.aeropuertoId, a._id),
                Builders<Ruta>.Update
                    .Set(r => r.origen.codigoIATA, a.codigoIATA)
                    .Set(r => r.origen.nombre, a.nombre)
                    .Set(r => r.origen.localidad, a.localidad));

            // Rutas donde es destino
            await _context.Rutas.UpdateManyAsync(
                Builders<Ruta>.Filter.Eq(r => r.destino.aeropuertoId, a._id),
                Builders<Ruta>.Update
                    .Set(r => r.destino.codigoIATA, a.codigoIATA)
                    .Set(r => r.destino.nombre, a.nombre)
                    .Set(r => r.destino.localidad, a.localidad));

            // Vuelos donde es origen
            await _context.Vuelos.UpdateManyAsync(
                Builders<Vuelo>.Filter.Eq(v => v.ruta.origen.aeropuertoId, a._id),
                Builders<Vuelo>.Update
                    .Set(v => v.ruta.origen.codigoIATA, a.codigoIATA)
                    .Set(v => v.ruta.origen.nombre, a.nombre)
                    .Set(v => v.ruta.origen.localidad, a.localidad));

            // Vuelos donde es destino
            await _context.Vuelos.UpdateManyAsync(
                Builders<Vuelo>.Filter.Eq(v => v.ruta.destino.aeropuertoId, a._id),
                Builders<Vuelo>.Update
                    .Set(v => v.ruta.destino.codigoIATA, a.codigoIATA)
                    .Set(v => v.ruta.destino.nombre, a.nombre)
                    .Set(v => v.ruta.destino.localidad, a.localidad));
        }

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
