using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    // Las frecuencias NO tienen coleccion propia: viven embebidas en rutas.frecuencias.
    // El id de las acciones es el idSql de la frecuencia.
    [Authorize(Roles = "Superusuario,Administrador")]
    public class FrecuenciasController : Controller
    {
        private readonly AerolineaMongoContext _context;
        private static readonly string[] Dias = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

        public FrecuenciasController(AerolineaMongoContext context)
        {
            _context = context;
        }

        // GET: Frecuencias
        public async Task<IActionResult> Index()
        {
            var rutas = await _context.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            var lista = rutas
                .SelectMany(r => r.frecuencias.Select(f => Armar(r, f)))
                .OrderBy(x => x.RutaTexto).ThenBy(x => x.Frecuencia.diaSemana).ThenBy(x => x.Frecuencia.horaSalida)
                .ToList();
            return View(lista);
        }

        // GET: Frecuencias/Details/5
        public async Task<IActionResult> Details(int id)
        {
            var ruta = await BuscarRutaAsync(id);
            if (ruta == null)
            {
                return NotFound();
            }

            return View(Armar(ruta, ruta.frecuencias.First(f => f.idSql == id)));
        }

        // GET: Frecuencias/Create
        public async Task<IActionResult> Create()
        {
            var form = new FrecuenciaRuta { diaSemana = 1, activa = true };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Frecuencias/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("rutaId,diaSemana,horaSalida,horaLlegada,activa")] FrecuenciaRuta form)
        {
            Ruta? ruta = null;
            if (ModelState.IsValid)
            {
                ruta = await ValidarRutaAsync(form);
            }

            if (!ModelState.IsValid || ruta == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                // idSql de la frecuencia = maximo de TODAS las frecuencias de TODAS las rutas + 1
                var nueva = Normalizar(form, await SiguienteIdFrecuenciaAsync());
                await _context.Rutas.UpdateOneAsync(
                    r => r._id == ruta._id,
                    Builders<Ruta>.Update.Push(r => r.frecuencias, nueva));
                return RedirectToAction(nameof(Index));
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError("", MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Frecuencias/Edit/5
        public async Task<IActionResult> Edit(int id)
        {
            var ruta = await BuscarRutaAsync(id);
            if (ruta == null)
            {
                return NotFound();
            }

            var f = ruta.frecuencias.First(x => x.idSql == id);
            var form = new FrecuenciaRuta
            {
                idSql = f.idSql,
                rutaId = ruta._id,
                diaSemana = f.diaSemana,
                horaSalida = Hora(f.horaSalida),
                horaLlegada = Hora(f.horaLlegada),
                activa = f.activa
            };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Frecuencias/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("idSql,rutaId,diaSemana,horaSalida,horaLlegada,activa")] FrecuenciaRuta form)
        {
            if (id != form.idSql)
            {
                return NotFound();
            }

            var rutaActual = await BuscarRutaAsync(id);
            if (rutaActual == null)
            {
                return NotFound();
            }
            var original = rutaActual.frecuencias.First(f => f.idSql == id);

            Ruta? rutaDestino = null;
            if (ModelState.IsValid)
            {
                rutaDestino = await ValidarRutaAsync(form);
            }

            if (ModelState.IsValid && rutaDestino != null)
            {
                // Los vuelos llevan copiados dia y horario (y ruta): si ya hay vuelos solo se puede activar/desactivar
                var cambiaProgramacion = rutaDestino._id != rutaActual._id
                    || original.diaSemana != form.diaSemana
                    || Hora(original.horaSalida) != Hora(form.horaSalida)
                    || Hora(original.horaLlegada) != Hora(form.horaLlegada);
                if (cambiaProgramacion && await TieneVuelosAsync(id))
                {
                    ModelState.AddModelError("", "La frecuencia ya tiene vuelos: no se puede cambiar su ruta, día ni horario (solo activarla o desactivarla).");
                }
            }

            if (!ModelState.IsValid || rutaDestino == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var editada = Normalizar(form, id);
                if (rutaDestino._id == rutaActual._id)
                {
                    // Misma ruta: se reemplaza la ruta completa con la frecuencia modificada
                    var indice = rutaActual.frecuencias.FindIndex(f => f.idSql == id);
                    rutaActual.frecuencias[indice] = editada;
                    await _context.Rutas.ReplaceOneAsync(r => r._id == rutaActual._id, rutaActual);
                }
                else
                {
                    // Cambia de ruta: se saca de la anterior y se agrega a la nueva
                    await _context.Rutas.UpdateOneAsync(
                        r => r._id == rutaActual._id,
                        Builders<Ruta>.Update.PullFilter(r => r.frecuencias, f => f.idSql == id));
                    await _context.Rutas.UpdateOneAsync(
                        r => r._id == rutaDestino._id,
                        Builders<Ruta>.Update.Push(r => r.frecuencias, editada));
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

        // GET: Frecuencias/Delete/5
        public async Task<IActionResult> Delete(int id)
        {
            var ruta = await BuscarRutaAsync(id);
            if (ruta == null)
            {
                return NotFound();
            }

            return View(Armar(ruta, ruta.frecuencias.First(f => f.idSql == id)));
        }

        // POST: Frecuencias/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var ruta = await BuscarRutaAsync(id);
            if (ruta == null)
            {
                return NotFound();
            }

            // Mongo no tiene claves foraneas: revisamos a mano si hay vuelos con esta frecuencia
            if (await TieneVuelosAsync(id))
            {
                ModelState.AddModelError("", "No se puede eliminar: existen vuelos programados con esta frecuencia.");
                return View("Delete", Armar(ruta, ruta.frecuencias.First(f => f.idSql == id)));
            }

            await _context.Rutas.UpdateOneAsync(
                r => r._id == ruta._id,
                Builders<Ruta>.Update.PullFilter(r => r.frecuencias, f => f.idSql == id));
            return RedirectToAction(nameof(Index));
        }

        // ======================= METODOS DE APOYO =======================

        private async Task<Ruta?> BuscarRutaAsync(int idFrecuencia)
        {
            if (idFrecuencia <= 0)
            {
                return null;
            }
            return await _context.Rutas
                .Find(Builders<Ruta>.Filter.ElemMatch(r => r.frecuencias, f => f.idSql == idFrecuencia))
                .FirstOrDefaultAsync();
        }

        private async Task<bool> TieneVuelosAsync(int idFrecuencia) =>
            await _context.Vuelos.Find(v => v.frecuencia.idSql == idFrecuencia).AnyAsync();

        private async Task<int> SiguienteIdFrecuenciaAsync()
        {
            var rutas = await _context.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            var maximo = rutas.SelectMany(r => r.frecuencias).Select(f => f.idSql).DefaultIfEmpty(0).Max();
            return maximo + 1;
        }

        // La ruta elegida debe existir
        private async Task<Ruta?> ValidarRutaAsync(FrecuenciaRuta form)
        {
            Ruta? ruta = null;
            if (!string.IsNullOrEmpty(form.rutaId) && ObjectId.TryParse(form.rutaId, out _))
            {
                ruta = await _context.Rutas.Find(r => r._id == form.rutaId).FirstOrDefaultAsync();
            }
            if (ruta == null)
            {
                ModelState.AddModelError(nameof(FrecuenciaRuta.rutaId), "Seleccione una ruta válida.");
            }
            return ruta;
        }

        // Las horas se guardan como "HH:mm:ss"
        private static FrecuenciaRuta Normalizar(FrecuenciaRuta form, int idSql) => new FrecuenciaRuta
        {
            idSql = idSql,
            diaSemana = form.diaSemana,
            horaSalida = ConHoraCompleta(form.horaSalida),
            horaLlegada = ConHoraCompleta(form.horaLlegada),
            activa = form.activa
        };

        private static string ConHoraCompleta(string hora) => hora.Length == 5 ? hora + ":00" : hora;
        private static string Hora(string hora) => hora.Length >= 5 ? hora.Substring(0, 5) : hora;

        private static FrecuenciaConRuta Armar(Ruta r, FrecuenciaRuta f) => new FrecuenciaConRuta
        {
            RutaId = r._id,
            RutaTexto = r.origen.codigoIATA + " → " + r.destino.codigoIATA,
            RutaActiva = r.activa,
            Frecuencia = f
        };

        private async Task CargarListasAsync(FrecuenciaRuta form)
        {
            var rutas = await _context.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            ViewData["Rutas"] = new SelectList(
                rutas.OrderBy(r => r.origen.codigoIATA).ThenBy(r => r.destino.codigoIATA)
                    .Select(r => new
                    {
                        Id = r._id,
                        Texto = r.origen.codigoIATA + " → " + r.destino.codigoIATA + (r.activa ? "" : " (inactiva)")
                    }),
                "Id", "Texto", form.rutaId);

            ViewData["DiasSemana"] = new SelectList(
                Enumerable.Range(1, 7).Select(d => new { Id = d, Texto = Dias[d] }),
                "Id", "Texto", form.diaSemana);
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
