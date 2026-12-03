using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using System.Diagnostics;

namespace MoldeMVC_Core.Controllers
{
    public class HomeController : Controller
    {
        private readonly AerolineaMongoContext _context;
        private readonly ILogger<HomeController> _logger;

        public HomeController(AerolineaMongoContext context, ILogger<HomeController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // Pantalla 1: página de inicio con el buscador de vuelos
        public async Task<IActionResult> Index()
        {
            var rutas = await _context.Rutas.Find(r => r.activa).ToListAsync();
            var origenes = rutas
                .Select(r => r.origen)
                .GroupBy(o => o.aeropuertoId)
                .Select(g => g.First())
                .OrderBy(o => o.localidad)
                .Select(o => new { Id = o.aeropuertoId, Texto = o.localidad + " (" + o.codigoIATA + ")" })
                .ToList();
            ViewBag.OrigenId = new SelectList(origenes, "Id", "Texto");

            // Destino: todos los aeropuertos con rutas activas (origen o destino)
            var destinos = rutas
                .SelectMany(r => new[] { r.origen, r.destino })
                .GroupBy(a => a.aeropuertoId)
                .Select(g => g.First())
                .OrderBy(a => a.localidad)
                .Select(a => new { Id = a.aeropuertoId, Texto = a.localidad + " (" + a.codigoIATA + ")" })
                .ToList();
            ViewBag.DestinoId = new SelectList(destinos, "Id", "Texto");
            return View();
        }

        public IActionResult About()
        {
            ViewBag.Message = "Sistema de reservas de Aerolínea VIP.";
            return View();
        }

        public IActionResult Contact()
        {
            ViewBag.Message = "Contacto.";
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error(int? codigo)
        {
            ViewBag.Codigo = codigo;
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
