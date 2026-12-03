using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    // Datos del emisor de comprobantes: solo puede existir UN registro (sin Delete).
    [Authorize(Roles = "Superusuario,Administrador")]
    public class DatosEmisorController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public DatosEmisorController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: DatosEmisor
        public async Task<IActionResult> Index()
        {
            var datos = await _context.DatosEmisor.Find(Builders<DatosEmisor>.Filter.Empty).ToListAsync();
            return View(datos);
        }

        // GET: DatosEmisor/Details/5
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var datos = await _context.DatosEmisor.Find(d => d._id == id).FirstOrDefaultAsync();
            if (datos == null)
            {
                return NotFound();
            }

            return View(datos);
        }

        // GET: DatosEmisor/Create (solo si no existe ninguno)
        public async Task<IActionResult> Create()
        {
            if (await ExisteAlgunoAsync())
            {
                TempData["Mensaje"] = "Ya existen los datos del emisor: solo se pueden editar.";
                return RedirectToAction(nameof(Index));
            }

            return View(new DatosEmisor());
        }

        // POST: DatosEmisor/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("nombreComercial,identificacion,direccion,telefono,correo,leyendaComprobante")] DatosEmisor form)
        {
            if (await ExisteAlgunoAsync())
            {
                TempData["Mensaje"] = "Ya existen los datos del emisor: solo se pueden editar.";
                return RedirectToAction(nameof(Index));
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                form._id = ObjectId.GenerateNewId().ToString();
                form.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_context.DatosEmisor);
                await _context.DatosEmisor.InsertOneAsync(form);
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                return View(form);
            }
        }

        // GET: DatosEmisor/Edit/5
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var datos = await _context.DatosEmisor.Find(d => d._id == id).FirstOrDefaultAsync();
            if (datos == null)
            {
                return NotFound();
            }

            return View(datos);
        }

        // POST: DatosEmisor/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("_id,nombreComercial,identificacion,direccion,telefono,correo,leyendaComprobante")] DatosEmisor form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.DatosEmisor.Find(d => d._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                form.idSql = original.idSql;
                var resultado = await _context.DatosEmisor.ReplaceOneAsync(d => d._id == id, form);
                if (resultado.MatchedCount == 0)
                {
                    return NotFound();
                }
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                return View(form);
            }
        }

        private async Task<bool> ExisteAlgunoAsync() =>
            await _context.DatosEmisor.Find(Builders<DatosEmisor>.Filter.Empty).AnyAsync();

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
