using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Roles = "Superusuario,Administrador,Counter")]
    public class PasajerosController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public PasajerosController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Pasajeros?q=texto  (busca por documento o nombre)
        public async Task<IActionResult> Index(string? q)
        {
            var filtro = Builders<Pasajero>.Filter.Empty;
            if (!string.IsNullOrWhiteSpace(q))
            {
                // Cada palabra debe aparecer en documento, nombres o apellidos
                foreach (var palabra in q.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var regex = new BsonRegularExpression(Regex.Escape(palabra), "i");
                    filtro &= Builders<Pasajero>.Filter.Regex(p => p.numeroDocumento, regex)
                            | Builders<Pasajero>.Filter.Regex(p => p.nombres, regex)
                            | Builders<Pasajero>.Filter.Regex(p => p.apellidos, regex);
                }
            }

            var pasajeros = await _context.Pasajeros
                .Find(filtro)
                .SortBy(p => p.apellidos).ThenBy(p => p.nombres)
                .ToListAsync();

            ViewData["Busqueda"] = q;
            return View(pasajeros);
        }

        // GET: Pasajeros/Details/5  (pantalla 20: asignaciones del pasajero)
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var pasajero = await _context.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null)
            {
                return NotFound();
            }

            var asignaciones = await _context.Asignaciones
                .Find(a => a.pasajeroId == id)
                .SortByDescending(a => a.fechaAsignacion)
                .ToListAsync();

            var idsVuelos = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = idsVuelos.Count == 0
                ? new List<Vuelo>()
                : await _context.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, idsVuelos)).ToListAsync();
            var estados = await _context.Catalogos.Find(c => c.tipo == "EstadoAsignacion").ToListAsync();

            ViewData["Asignaciones"] = asignaciones;
            ViewData["Vuelos"] = vuelos.ToDictionary(v => v._id, v => v);
            ViewData["EstadosAsignacion"] = estados.ToDictionary(e => e.codigo, e => e.descripcion);

            return View(pasajero);
        }

        // GET: Pasajeros/Create
        public async Task<IActionResult> Create()
        {
            var form = new Pasajero { tipoDocumentoCodigo = "CEDULA" };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Pasajeros/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("tipoDocumentoCodigo,numeroDocumento,nombres,apellidos,fechaNacimiento,correo,telefono")] Pasajero form)
        {
            TipoDocumentoPasajero? tipo = null;
            if (ModelState.IsValid)
            {
                tipo = await ValidarAsync(form, null);
            }

            if (!ModelState.IsValid || tipo == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                form._id = ObjectId.GenerateNewId().ToString();
                form.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_context.Pasajeros);
                form.tipoDocumento = tipo;
                form.fechaNacimiento = SoloFecha(form.fechaNacimiento);
                form.fechaRegistro = DateTime.UtcNow;

                await _context.Pasajeros.InsertOneAsync(form);
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Pasajeros/Edit/5
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var pasajero = await _context.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null)
            {
                return NotFound();
            }

            pasajero.tipoDocumentoCodigo = pasajero.tipoDocumento.codigo;
            pasajero.fechaNacimiento = pasajero.fechaNacimiento?.Date;

            await CargarListasAsync(pasajero);
            return View(pasajero);
        }

        // POST: Pasajeros/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("_id,tipoDocumentoCodigo,numeroDocumento,nombres,apellidos,fechaNacimiento,correo,telefono")] Pasajero form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            TipoDocumentoPasajero? tipo = null;
            if (ModelState.IsValid)
            {
                tipo = await ValidarAsync(form, id);
            }

            if (!ModelState.IsValid || tipo == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                form.idSql = original.idSql;
                form.tipoDocumento = tipo;
                form.fechaNacimiento = SoloFecha(form.fechaNacimiento);
                form.fechaRegistro = original.fechaRegistro;

                var resultado = await _context.Pasajeros.ReplaceOneAsync(p => p._id == id, form);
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

        // GET: Pasajeros/Delete/5
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var pasajero = await _context.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null)
            {
                return NotFound();
            }

            return View(pasajero);
        }

        // POST: Pasajeros/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var pasajero = await _context.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null)
            {
                return NotFound();
            }

            // Mongo no tiene claves foraneas: revisamos a mano si tiene asignaciones
            if (await _context.Asignaciones.Find(a => a.pasajeroId == id).AnyAsync())
            {
                ModelState.AddModelError("", "No se puede eliminar: el pasajero tiene asignaciones de asiento registradas.");
                return View("Delete", pasajero);
            }

            await _context.Pasajeros.DeleteOneAsync(p => p._id == id);
            return RedirectToAction(nameof(Index));
        }

        // ======================= METODOS DE APOYO =======================

        private async Task CargarListasAsync(Pasajero form)
        {
            var tipos = await _context.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad").SortBy(c => c.descripcion).ToListAsync();
            ViewData["TiposDocumento"] = new SelectList(tipos, "codigo", "descripcion", form.tipoDocumentoCodigo);
        }

        // Lee el tipo de documento del catalogo y revisa que (tipo, numero) no se repita
        private async Task<TipoDocumentoPasajero?> ValidarAsync(Pasajero form, string? excluirId)
        {
            var tipoCat = await _context.Catalogos
                .Find(c => c.tipo == "TipoDocumentoIdentidad" && c.codigo == form.tipoDocumentoCodigo)
                .FirstOrDefaultAsync();
            if (tipoCat == null)
            {
                ModelState.AddModelError(nameof(Pasajero.tipoDocumentoCodigo), "Seleccione un tipo de documento válido.");
                return null;
            }

            var filtro = Builders<Pasajero>.Filter.Eq(p => p.tipoDocumento.codigo, tipoCat.codigo)
                       & Builders<Pasajero>.Filter.Eq(p => p.numeroDocumento, form.numeroDocumento);
            if (excluirId != null)
            {
                filtro &= Builders<Pasajero>.Filter.Ne(p => p._id, excluirId);
            }
            if (await _context.Pasajeros.Find(filtro).AnyAsync())
            {
                ModelState.AddModelError(nameof(Pasajero.numeroDocumento),
                    "Ya existe un pasajero con ese tipo y número de documento.");
                return null;
            }

            return new TipoDocumentoPasajero { codigo = tipoCat.codigo, descripcion = tipoCat.descripcion };
        }

        private static DateTime? SoloFecha(DateTime? fecha) =>
            fecha.HasValue ? DateTime.SpecifyKind(fecha.Value.Date, DateTimeKind.Utc) : null;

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
