using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    // Reemplaza a los antiguos controladores de catalogos (MetodoPagos, MarcaTarjetas, ModeloAeronaves...).
    [Authorize(Roles = "Superusuario,Administrador")]
    public class CatalogosController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public CatalogosController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Catalogos?tipo=MetodoPago
        public async Task<IActionResult> Index(string? tipo)
        {
            var filtro = string.IsNullOrEmpty(tipo)
                ? Builders<Catalogo>.Filter.Empty
                : Builders<Catalogo>.Filter.Eq(c => c.tipo, tipo);

            var catalogos = await _context.Catalogos
                .Find(filtro)
                .SortBy(c => c.tipo).ThenBy(c => c.codigo)
                .ToListAsync();

            ViewData["Tipos"] = new SelectList(await ObtenerTiposAsync(), tipo);
            ViewData["TipoSeleccionado"] = tipo;
            return View(catalogos);
        }

        // GET: Catalogos/Details/5
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var catalogo = await _context.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null)
            {
                return NotFound();
            }

            return View(catalogo);
        }

        // GET: Catalogos/Create?tipo=MetodoPago
        public async Task<IActionResult> Create(string? tipo)
        {
            var form = new Catalogo { tipo = tipo ?? "" };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Catalogos/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("tipo,codigo,descripcion,ocupaInventario,estadoVisual,activo,activa,longitudNumero,longitudCodigoSeguridad,prefijosReferencia")] Catalogo form)
        {
            if (ModelState.IsValid)
            {
                if (form.EsEstadoSistema)
                {
                    ModelState.AddModelError(nameof(Catalogo.tipo), "Los estados del sistema no admiten nuevos valores: solo se pueden editar sus descripciones.");
                }
                else if (await _context.Catalogos.Find(c => c.tipo == form.tipo && c.codigo == form.codigo).AnyAsync())
                {
                    ModelState.AddModelError(nameof(Catalogo.codigo), "Ya existe ese código en el tipo de catálogo seleccionado.");
                }
            }

            if (!ModelState.IsValid)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                form._id = ObjectId.GenerateNewId().ToString();
                await _context.Catalogos.InsertOneAsync(form);
                return RedirectToAction(nameof(Index), new { tipo = form.tipo });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Catalogos/Edit/5
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var catalogo = await _context.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null)
            {
                return NotFound();
            }

            return View(catalogo);
        }

        // POST: Catalogos/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("_id,tipo,codigo,descripcion,ocupaInventario,estadoVisual,activo,activa,longitudNumero,longitudCodigoSeguridad,prefijosReferencia")] Catalogo form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            // El tipo y el codigo no se cambian al editar: otros documentos guardan ese codigo como texto.
            form.tipo = original.tipo;
            form.codigo = original.codigo;
            ModelState.Remove(nameof(Catalogo.tipo));
            ModelState.Remove(nameof(Catalogo.codigo));

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                if (original.EsEstadoSistema)
                {
                    // Estados del sistema: solo se edita la descripcion
                    await _context.Catalogos.UpdateOneAsync(
                        c => c._id == id,
                        Builders<Catalogo>.Update.Set(c => c.descripcion, form.descripcion));
                }
                else
                {
                    var resultado = await _context.Catalogos.ReplaceOneAsync(c => c._id == id, form);
                    if (resultado.MatchedCount == 0)
                    {
                        return NotFound();
                    }
                }
                return RedirectToAction(nameof(Index), new { tipo = original.tipo });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                return View(form);
            }
        }

        // GET: Catalogos/Delete/5
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var catalogo = await _context.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null)
            {
                return NotFound();
            }

            return View(catalogo);
        }

        // POST: Catalogos/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var catalogo = await _context.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null)
            {
                return NotFound();
            }

            if (catalogo.EsEstadoSistema)
            {
                ModelState.AddModelError("", "No se puede eliminar: los estados del sistema solo permiten editar su descripción.");
                return View("Delete", catalogo);
            }

            // Mongo no tiene claves foraneas: revisamos a mano si el codigo esta en uso
            if (await EstaEnUsoAsync(catalogo))
            {
                ModelState.AddModelError("", "No se puede eliminar: el código está en uso en otros registros.");
                return View("Delete", catalogo);
            }

            await _context.Catalogos.DeleteOneAsync(c => c._id == id);
            return RedirectToAction(nameof(Index), new { tipo = catalogo.tipo });
        }

        // ======================= METODOS DE APOYO =======================

        private async Task<List<string>> ObtenerTiposAsync()
        {
            var cursor = await _context.Catalogos.DistinctAsync(c => c.tipo, Builders<Catalogo>.Filter.Empty);
            var tipos = await cursor.ToListAsync();
            return tipos.OrderBy(t => t).ToList();
        }

        // Create: solo tipos que no son estados del sistema
        private async Task CargarListasAsync(Catalogo form)
        {
            var tipos = (await ObtenerTiposAsync()).Where(t => !t.StartsWith("Estado", StringComparison.Ordinal));
            ViewData["Tipos"] = new SelectList(tipos, form.tipo);
        }

        private async Task<bool> EstaEnUsoAsync(Catalogo c)
        {
            switch (c.tipo)
            {
                case "MetodoPago":
                    return await _context.Compras
                        .Find(Builders<Compra>.Filter.ElemMatch(x => x.pagos, p => p.metodoPago == c.codigo)).AnyAsync();
                case "MarcaTarjeta":
                    return await _context.Compras
                        .Find(Builders<Compra>.Filter.ElemMatch(x => x.pagos, p => p.marcaTarjeta == c.codigo)).AnyAsync();
                case "TipoDocumentoIdentidad":
                    return await _context.Pasajeros.Find(p => p.tipoDocumento.codigo == c.codigo).AnyAsync();
                case "Moneda":
                    return await _context.Compras.Find(x => x.moneda == c.codigo).AnyAsync();
                case "TipoComprobante":
                    return await _context.Compras
                        .Find(Builders<Compra>.Filter.ElemMatch(x => x.comprobantes, k => k.tipo == c.codigo)).AnyAsync();
                default:
                    return false;
            }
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
