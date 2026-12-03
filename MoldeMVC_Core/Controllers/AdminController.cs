using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // MOD-12 (Dashboard, pantalla 17) y MOD-10 (Reportes, pantalla 21, RF-045/046)
    [Authorize(Roles = "Superusuario,Administrador")]
    public class AdminController : Controller
    {
        private readonly AerolineaMongoContext _context;

        public AdminController(AerolineaMongoContext context)
        {
            _context = context;
        }

        private static DateTime Utc(DateTime f) => DateTime.SpecifyKind(f.Date, DateTimeKind.Utc);

        // ======================= DASHBOARD =======================

        // GET: Admin
        public async Task<IActionResult> Index(DateTime? desde, DateTime? hasta, string? estado)
        {
            var d = Utc(desde ?? ServicioReservas.AhoraEcuador);
            var h = Utc(hasta ?? ServicioReservas.AhoraEcuador.AddDays(30));
            if (h < d) h = d;

            var fv = Builders<Vuelo>.Filter;
            var filtro = fv.Gte(v => v.fechaOperacion, d) & fv.Lte(v => v.fechaOperacion, h);
            if (!string.IsNullOrEmpty(estado)) filtro &= fv.Eq(v => v.estado, estado);

            var vuelos = await _context.Vuelos.Find(filtro).SortBy(v => v.fechaOperacion).ToListAsync();
            var ids = vuelos.Select(v => v._id).ToList();
            var ocupan = ids.Count == 0
                ? new List<Asignacion>()
                : await _context.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.In(a => a.vueloId, ids));
            Vuelo.CalcularOcupacion(vuelos, ocupan);

            var conAeronave = vuelos.Where(v => v.aeronave != null).ToList();
            var capacidad = conAeronave.Sum(v => v.aeronave!.capacidadAsientos);
            var ocupados = conAeronave.Sum(v => v.AsientosOcupados);
            ViewBag.Vuelos = vuelos;
            ViewBag.Capacidad = capacidad;
            ViewBag.Ocupados = ocupados;
            ViewBag.PorcentajeGlobal = capacidad == 0 ? 0.0 : Math.Round(ocupados * 100.0 / capacidad, 1);
            ViewBag.SinAeronave = vuelos.Count(v => v.aeronave == null && v.estado != "CANCELADO");

            var fr = Builders<Reserva>.Filter;
            ViewBag.ReservasPendientes = await _context.Reservas.CountDocumentsAsync(fr.Eq(r => r.estado, "PENDIENTE"));
            ViewBag.ReservasConfirmadas = await _context.Reservas.CountDocumentsAsync(fr.Eq(r => r.estado, "CONFIRMADA"));

            // Compras recientes (ultimas 10) con codigo de reserva
            var compras = await _context.Compras.Find(Builders<Compra>.Filter.Empty)
                .SortByDescending(c => c.fechaCompra).Limit(10).ToListAsync();
            var reservaIds = compras.Select(c => c.reservaId).Distinct().ToList();
            var reservas = reservaIds.Count == 0
                ? new List<Reserva>()
                : await _context.Reservas.Find(fr.In(r => r._id, reservaIds)).ToListAsync();
            ViewBag.Compras = compras;
            ViewBag.CodigosReserva = reservas.ToDictionary(r => r._id, r => r.CodigoTexto);

            // Estado de la flota con su proximo vuelo
            var aeronaves = await _context.Aeronaves.Find(Builders<Aeronave>.Filter.Empty)
                .SortBy(a => a.matricula).ToListAsync();
            var hoy = Utc(ServicioReservas.AhoraEcuador);
            var proximos = await _context.Vuelos
                .Find(fv.Gte(v => v.fechaOperacion, hoy) & fv.Ne(v => v.estado, "CANCELADO") & fv.Exists(v => v.aeronave))
                .SortBy(v => v.fechaOperacion).ToListAsync();
            proximos = proximos.Where(v => v.aeronave != null).ToList();
            ViewBag.Aeronaves = aeronaves;
            ViewBag.ProximoVuelo = aeronaves.ToDictionary(
                a => a._id,
                a => proximos.FirstOrDefault(v => v.aeronave!.aeronaveId == a._id));

            var estados = await _context.Catalogos.Find(c => c.tipo == "EstadoVuelo").SortBy(c => c.descripcion).ToListAsync();
            ViewData["Estados"] = new SelectList(estados, "codigo", "descripcion", estado);
            ViewBag.Desde = d;
            ViewBag.Hasta = h;
            return View();
        }

        // ======================= REPORTES =======================

        // GET: Admin/Reportes
        public async Task<IActionResult> Reportes(DateTime? desde, DateTime? hasta, string? agrupar, bool consultar = false)
        {
            var d = (desde ?? ServicioReservas.AhoraEcuador.AddDays(-30)).Date;
            var h = (hasta ?? ServicioReservas.AhoraEcuador.AddDays(30)).Date;
            agrupar = NormalizarAgrupacion(agrupar);
            ViewBag.Desde = d;
            ViewBag.Hasta = h;
            ViewBag.Agrupar = agrupar;
            ViewBag.Consultado = false;
            ViewBag.Corte = ServicioReservas.AhoraEcuador;

            if (!consultar && desde == null && hasta == null) return View();

            var error = ValidarRango(d, h);
            if (error != null)
            {
                ViewBag.Error = error;
                return View();
            }

            var (filas, comercial) = await ConstruirReportesAsync(d, h, agrupar);
            ViewBag.Consultado = true;
            ViewBag.Filas = filas;
            ViewBag.Comercial = comercial;
            return View();
        }

        // GET: Admin/Exportar : descarga CSV generado en el servidor
        public async Task<IActionResult> Exportar(DateTime? desde, DateTime? hasta, string? agrupar)
        {
            var d = (desde ?? ServicioReservas.AhoraEcuador.AddDays(-30)).Date;
            var h = (hasta ?? ServicioReservas.AhoraEcuador.AddDays(30)).Date;
            agrupar = NormalizarAgrupacion(agrupar);
            var error = ValidarRango(d, h);
            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Reportes));
            }

            var (filas, comercial) = await ConstruirReportesAsync(d, h, agrupar);
            using var ms = new MemoryStream();
            await using (var w = new StreamWriter(ms, new UTF8Encoding(true), 1024, leaveOpen: true))
            {
                await w.WriteLineAsync("Reporte de ocupacion (agrupado por " + agrupar.ToLowerInvariant() + ")");
                await w.WriteLineAsync("Periodo;" + d.ToString("yyyy-MM-dd") + ";" + h.ToString("yyyy-MM-dd"));
                await w.WriteLineAsync("Agrupacion;Detalle;Vuelos;Capacidad;Ocupados;Disponibles;Ocupacion %");
                foreach (var f in filas)
                {
                    await w.WriteLineAsync(string.Join(";", Csv(f.Clave), Csv(f.Detalle), f.Vuelos, f.Capacidad, f.Ocupados, f.Disponibles,
                        f.Porcentaje.ToString("0.0", CultureInfo.InvariantCulture)));
                }
                await w.WriteLineAsync();
                await w.WriteLineAsync("Actividad comercial del periodo");
                await w.WriteLineAsync("Indicador;Valor");
                foreach (var (k, v) in comercial) await w.WriteLineAsync(Csv(k) + ";" + Csv(v));
                await w.FlushAsync();
            }
            var nombre = "reporte_" + d.ToString("yyyyMMdd") + "_" + h.ToString("yyyyMMdd") + ".csv";
            return File(ms.ToArray(), "text/csv", nombre);
        }

        private static string NormalizarAgrupacion(string? a) =>
            a == "FECHA" || a == "RUTA" ? a : "VUELO";

        private static string? ValidarRango(DateTime d, DateTime h)
        {
            if (h < d || (h - d).TotalDays > 365) return "El rango de fechas no es válido (máximo 366 días y la fecha final no puede ser anterior a la inicial).";
            return null;
        }

        private static string Csv(string? s)
        {
            s ??= "";
            return s.Contains(';') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        private async Task<(List<FilaReporte>, List<(string, string)>)> ConstruirReportesAsync(DateTime desde, DateTime hasta, string agrupar)
        {
            var d = Utc(desde);
            var h = Utc(hasta);
            var hExclusivo = h.AddDays(1);
            var inv = CultureInfo.InvariantCulture;

            // ---- RF-045: ocupacion ----
            var fv = Builders<Vuelo>.Filter;
            var vuelos = await _context.Vuelos
                .Find(fv.Gte(v => v.fechaOperacion, d) & fv.Lte(v => v.fechaOperacion, h) & fv.Ne(v => v.estado, "CANCELADO"))
                .SortBy(v => v.fechaOperacion).ToListAsync();
            var ids = vuelos.Select(v => v._id).ToList();
            var ocupan = ids.Count == 0
                ? new List<Asignacion>()
                : await _context.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.In(a => a.vueloId, ids));
            Vuelo.CalcularOcupacion(vuelos, ocupan);

            var filas = agrupar switch
            {
                "FECHA" => vuelos.GroupBy(v => v.fechaOperacion.Date).OrderBy(g => g.Key)
                    .Select(g => Fila(g.Key.ToString("dd/MM/yyyy", inv), "", g)).ToList(),
                "RUTA" => vuelos.GroupBy(v => v.RutaTexto).OrderBy(g => g.Key)
                    .Select(g => Fila(g.Key, g.First().ruta.origen.localidad + " a " + g.First().ruta.destino.localidad, g)).ToList(),
                _ => vuelos.Select(v => Fila("Vuelo " + v.idSql + " · " + v.FechaTexto, v.RutaTexto + " · " + v.HorarioTexto, new[] { v })).ToList()
            };

            // ---- RF-046: actividad comercial ----
            var fc = Builders<Compra>.Filter;
            var compras = await _context.Compras
                .Find(fc.Or(
                    fc.And(fc.Gte(c => c.fechaCompra, d), fc.Lt(c => c.fechaCompra, hExclusivo)),
                    fc.ElemMatch(c => c.pagos, p => p.fechaPago >= d && p.fechaPago < hExclusivo)))
                .ToListAsync();
            var comprasPeriodo = compras.Where(c => c.fechaCompra >= d && c.fechaCompra < hExclusivo).ToList();
            var pagos = compras.SelectMany(c => c.pagos).Where(p => p.fechaPago >= d && p.fechaPago < hExclusivo).ToList();
            var fr = Builders<Reserva>.Filter;
            var reservasCanceladas = await _context.Reservas.CountDocumentsAsync(
                fr.Eq(r => r.estado, "CANCELADA") & fr.Gte(r => r.fechaCreacion, d) & fr.Lt(r => r.fechaCreacion, hExclusivo));
            var reservasPeriodo = await _context.Reservas.CountDocumentsAsync(
                fr.Gte(r => r.fechaCreacion, d) & fr.Lt(r => r.fechaCreacion, hExclusivo));

            var comercial = new List<(string, string)>
            {
                ("Reservas creadas", reservasPeriodo.ToString(inv)),
                ("Número de compras", comprasPeriodo.Count.ToString(inv)),
                ("Importe pagado (compras pagadas)", comprasPeriodo.Where(c => c.estado == "PAGADA").Sum(c => c.importe).ToString("N2", inv)),
                ("Cancelaciones (reservas canceladas)", reservasCanceladas.ToString(inv)),
                ("Compras anuladas", comprasPeriodo.Count(c => c.estado == "ANULADA").ToString(inv)),
                ("Pagos aprobados", pagos.Count(p => p.estado == "APROBADO").ToString(inv)),
                ("Pagos rechazados", pagos.Count(p => p.estado == "RECHAZADO").ToString(inv)),
                ("Pagos reversados", pagos.Count(p => p.estado == "REVERSADO").ToString(inv))
            };
            return (filas, comercial);
        }

        private static FilaReporte Fila(string clave, string detalle, IEnumerable<Vuelo> vuelos)
        {
            var lista = vuelos.ToList();
            return new FilaReporte
            {
                Clave = clave,
                Detalle = detalle,
                Vuelos = lista.Count,
                Capacidad = lista.Sum(v => v.aeronave?.capacidadAsientos ?? 0),
                Ocupados = lista.Sum(v => v.AsientosOcupados)
            };
        }
    }
}
