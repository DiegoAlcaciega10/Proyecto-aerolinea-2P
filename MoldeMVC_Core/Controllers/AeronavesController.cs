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
    public class AeronavesController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public AeronavesController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Aeronaves
        public async Task<IActionResult> Index()
        {
            var aeronaves = await _context.Aeronaves
                .Find(Builders<Aeronave>.Filter.Empty)
                .SortBy(a => a.matricula)
                .ToListAsync();
            return View(aeronaves);
        }

        // GET: Aeronaves/Details/5  (pantalla 19: revisar asignaciones de la aeronave)
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeronave = await _context.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null)
            {
                return NotFound();
            }

            // Vuelos asignados a esta aeronave (la aeronave va embebida en el vuelo)
            var hoy = DateTime.SpecifyKind(ServicioReservas.AhoraEcuador.Date, DateTimeKind.Utc);
            var proximos = await _context.Vuelos
                .Find(Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, id)
                    & Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, hoy))
                .SortBy(v => v.fechaOperacion)
                .ToListAsync();
            ViewData["VuelosProximos"] = proximos;

            return View(aeronave);
        }

        // GET: Aeronaves/Create
        public async Task<IActionResult> Create()
        {
            var form = new Aeronave { estado = "DISPONIBLE", modeloCapacidad = 7 };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Aeronaves/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("matricula,estado,modeloFabricante,modeloNombre,modeloCapacidad")] Aeronave form)
        {
            if (ModelState.IsValid)
            {
                await ValidarAsync(form, null);
            }

            if (!ModelState.IsValid)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var capacidad = form.modeloCapacidad!.Value;
                var aeronave = new Aeronave
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_context.Aeronaves),
                    matricula = form.matricula,
                    estado = form.estado,
                    modelo = await ArmarModeloAsync(form),
                    asientos = await GenerarAsientosAsync(capacidad)
                };

                await _context.Aeronaves.InsertOneAsync(aeronave);
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Aeronaves/Edit/5
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeronave = await _context.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null)
            {
                return NotFound();
            }

            aeronave.modeloFabricante = aeronave.modelo.fabricante;
            aeronave.modeloNombre = aeronave.modelo.nombre;
            aeronave.modeloCapacidad = aeronave.modelo.capacidadAsientos;

            await CargarListasAsync(aeronave);
            return View(aeronave);
        }

        // POST: Aeronaves/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("_id,matricula,estado,modeloFabricante,modeloNombre,modeloCapacidad")] Aeronave form)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _) || id != form._id)
            {
                return NotFound();
            }

            var original = await _context.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (original == null)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                await ValidarAsync(form, original);
            }

            if (!ModelState.IsValid)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var capacidad = form.modeloCapacidad!.Value;
                var modelo = await ArmarModeloAsync(form);

                var aeronave = new Aeronave
                {
                    _id = original._id,
                    idSql = original.idSql,
                    matricula = form.matricula,
                    estado = form.estado,
                    modelo = modelo,
                    // Si la capacidad cambia, los asientos se regeneran; si no, se conservan
                    asientos = capacidad == original.modelo.capacidadAsientos ? original.asientos : await GenerarAsientosAsync(capacidad)
                };

                var resultado = await _context.Aeronaves.ReplaceOneAsync(a => a._id == id, aeronave);
                if (resultado.MatchedCount == 0)
                {
                    return NotFound();
                }

                // CONTRAPARTIDA DE EMBEBER: los vuelos llevan COPIADOS matricula, modelo, fabricante y
                // capacidad de la aeronave. Si cambian aqui, se propagan a esas copias.
                await _context.Vuelos.UpdateManyAsync(
                    Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, id),
                    Builders<Vuelo>.Update
                        .Set(v => v.aeronave!.matricula, aeronave.matricula)
                        .Set(v => v.aeronave!.modelo, aeronave.modelo.nombre)
                        .Set(v => v.aeronave!.fabricante, aeronave.modelo.fabricante)
                        .Set(v => v.aeronave!.capacidadAsientos, aeronave.modelo.capacidadAsientos));

                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Aeronaves/Delete/5
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeronave = await _context.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null)
            {
                return NotFound();
            }

            return View(aeronave);
        }

        // POST: Aeronaves/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var aeronave = await _context.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null)
            {
                return NotFound();
            }

            // Mongo no tiene claves foraneas: revisamos a mano si hay vuelos con esta aeronave
            var tieneVuelos = await _context.Vuelos
                .Find(Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, id))
                .AnyAsync();
            if (tieneVuelos)
            {
                ModelState.AddModelError("", "No se puede eliminar: la aeronave tiene vuelos asignados.");
                return View("Delete", aeronave);
            }

            await _context.Aeronaves.DeleteOneAsync(a => a._id == id);
            return RedirectToAction(nameof(Index));
        }

        // ======================= METODOS DE APOYO =======================

        private async Task CargarListasAsync(Aeronave form)
        {
            var estados = await _context.Catalogos.Find(c => c.tipo == "EstadoAeronave").SortBy(c => c.descripcion).ToListAsync();
            ViewData["Estados"] = new SelectList(estados, "codigo", "descripcion", form.estado);
        }

        // Reglas de negocio: matricula unica, estado del catalogo, NO_DISPONIBLE sin vuelos futuros, capacidad
        private async Task ValidarAsync(Aeronave form, Aeronave? original)
        {
            var filtro = Builders<Aeronave>.Filter.Eq(a => a.matricula, form.matricula);
            if (original != null)
            {
                filtro &= Builders<Aeronave>.Filter.Ne(a => a._id, original._id);
            }
            if (await _context.Aeronaves.Find(filtro).AnyAsync())
            {
                ModelState.AddModelError(nameof(Aeronave.matricula), "Ya existe una aeronave con esa matrícula.");
            }

            var estadoValido = await _context.Catalogos
                .Find(c => c.tipo == "EstadoAeronave" && c.codigo == form.estado)
                .AnyAsync();
            if (!estadoValido)
            {
                ModelState.AddModelError(nameof(Aeronave.estado), "Seleccione un estado válido.");
            }

            if (original == null)
            {
                return;
            }

            // No pasa a NO_DISPONIBLE si tiene vuelos futuros no cancelados (se lista cuales)
            if (form.estado == "NO_DISPONIBLE" && original.estado != "NO_DISPONIBLE")
            {
                var hoy = DateTime.SpecifyKind(ServicioReservas.AhoraEcuador.Date, DateTimeKind.Utc);
                var futuros = await _context.Vuelos
                    .Find(Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, original._id)
                        & Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, hoy)
                        & Builders<Vuelo>.Filter.Ne(v => v.estado, "CANCELADO"))
                    .SortBy(v => v.fechaOperacion)
                    .ToListAsync();
                if (futuros.Count > 0)
                {
                    var detalle = string.Join("; ", futuros.Take(10).Select(v =>
                        v.ruta.origen.codigoIATA + "→" + v.ruta.destino.codigoIATA + " " + v.fechaOperacion.ToString("dd/MM/yyyy")));
                    ModelState.AddModelError(nameof(Aeronave.estado),
                        $"No se puede marcar como no disponible: tiene {futuros.Count} vuelo(s) futuro(s) sin cancelar ({detalle}"
                        + (futuros.Count > 10 ? "; ..." : "") + "). Reasigne o cancele esos vuelos primero.");
                }
            }

            // Si cambia la capacidad no puede dejar fuera asientos ya asignados en sus vuelos
            var nuevaCapacidad = form.modeloCapacidad ?? original.modelo.capacidadAsientos;
            if (nuevaCapacidad < original.modelo.capacidadAsientos)
            {
                var idsVuelos = await _context.Vuelos
                    .Find(Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, original._id))
                    .Project(v => v._id)
                    .ToListAsync();
                if (idsVuelos.Count > 0 && await _context.Asignaciones
                    .Find(Builders<Asignacion>.Filter.In(a => a.vueloId, idsVuelos)
                        & Builders<Asignacion>.Filter.Gt(a => a.numeroAsiento, nuevaCapacidad))
                    .AnyAsync())
                {
                    ModelState.AddModelError(nameof(Aeronave.modeloCapacidad),
                        "No se puede reducir la capacidad: hay asientos asignados fuera de la nueva capacidad.");
                }
            }
        }

        // Arma el subdocumento modelo. Reutiliza el idSql si ya existe un modelo igual en otra aeronave.
        private async Task<ModeloAeronave> ArmarModeloAsync(Aeronave form)
        {
            var todas = await _context.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).ToListAsync();
            var igual = todas.FirstOrDefault(a =>
                string.Equals(a.modelo.fabricante, form.modeloFabricante, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.modelo.nombre, form.modeloNombre, StringComparison.OrdinalIgnoreCase));
            var idSql = igual?.modelo.idSql ?? (todas.Select(a => a.modelo.idSql).DefaultIfEmpty(0).Max() + 1);

            return new ModeloAeronave
            {
                idSql = idSql,
                fabricante = form.modeloFabricante!.Trim(),
                nombre = form.modeloNombre!.Trim(),
                capacidadAsientos = form.modeloCapacidad!.Value
            };
        }

        // Genera los asientos 1..capacidad con el patron de las aeronaves existentes:
        // 1D, 2D, 2I, 3D, 3I, 4D, 4I ... (fila 1 solo lado derecho; luego pares D/I por fila).
        // Con capacidad 7 se copian los asientos de la aeronave AV-01.
        private async Task<List<Asiento>> GenerarAsientosAsync(int capacidad)
        {
            if (capacidad == 7)
            {
                var av01 = await _context.Aeronaves.Find(a => a.matricula == "AV-01").FirstOrDefaultAsync();
                if (av01 != null && av01.asientos.Count == 7)
                {
                    return av01.asientos.Select(s => new Asiento
                    {
                        numeroAsiento = s.numeroAsiento,
                        codigo = s.codigo,
                        fila = s.fila,
                        lado = s.lado,
                        ubicacion = s.ubicacion
                    }).ToList();
                }
            }

            var asientos = new List<Asiento>();
            for (int n = 1; n <= capacidad; n++)
            {
                int fila = n == 1 ? 1 : (n / 2) + 1;
                string lado = n == 1 ? "D" : (n % 2 == 0 ? "D" : "I");
                asientos.Add(new Asiento
                {
                    numeroAsiento = n,
                    codigo = fila + lado,
                    fila = fila,
                    lado = lado,
                    ubicacion = "Fila " + fila + ", lado " + (lado == "D" ? "derecho" : "izquierdo") + ", ventanilla"
                });
            }
            return asientos;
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
