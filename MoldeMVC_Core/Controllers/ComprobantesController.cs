using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // MOD-08 (pantalla 16): comprobantes academicos (DP-05, RF-031/032/033).
    [Authorize]
    public class ComprobantesController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly UserManager<ApplicationUser> _userManager;

        public ComprobantesController(AerolineaMongoContext db, UserManager<ApplicationUser> userManager)
        {
            _db = db;
            _userManager = userManager;
        }

        private bool EsPersonal => User.IsInRole(RolesUsuarios.Counter)
            || User.IsInRole(RolesUsuarios.Administrador)
            || User.IsInRole(RolesUsuarios.Superusuario);

        // ============================================================
        // Pantalla 16: listado (pasajero: los suyos; personal: todos, con filtros)
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Index(string? numero, string? tipo, DateTime? desde, DateTime? hasta)
        {
            var filtroCompras = FilterDefinition<Compra>.Empty;
            if (!EsPersonal)
            {
                var usuarioId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
                var propias = await _db.Reservas.Find(r => r.usuarioId == usuarioId).Project(r => r._id).ToListAsync();
                filtroCompras = Builders<Compra>.Filter.In(c => c.reservaId, propias);
            }

            var compras = await _db.Compras.Find(filtroCompras & Builders<Compra>.Filter.SizeGt(c => c.comprobantes, 0))
                .SortByDescending(c => c.fechaCompra).Limit(500).ToListAsync();

            numero = numero?.Trim();
            var d = desde.HasValue ? DateTime.SpecifyKind(desde.Value.Date, DateTimeKind.Utc) : (DateTime?)null;
            var h = hasta.HasValue ? DateTime.SpecifyKind(hasta.Value.Date.AddDays(1), DateTimeKind.Utc) : (DateTime?)null;

            foreach (var c in compras)
            {
                c.ComprobantesVista = c.comprobantes
                    .Where(x => (string.IsNullOrEmpty(tipo) || x.tipo == tipo)
                             && (string.IsNullOrEmpty(numero) || x.numero.Contains(numero, StringComparison.OrdinalIgnoreCase))
                             && (d == null || x.fechaEmision >= d)
                             && (h == null || x.fechaEmision < h))
                    .OrderByDescending(x => x.fechaEmision).ToList();
            }
            compras = compras.Where(c => c.ComprobantesVista.Count > 0).ToList();

            var reservaIds = compras.Select(c => c.reservaId).Distinct().ToList();
            var reservas = reservaIds.Count == 0
                ? new Dictionary<string, Reserva>()
                : (await _db.Reservas.Find(r => reservaIds.Contains(r._id)).ToListAsync()).ToDictionary(r => r._id);
            foreach (var c in compras)
            {
                c.Reserva = reservas.GetValueOrDefault(c.reservaId);
            }

            var tipos = await _db.Catalogos.Find(c => c.tipo == "TipoComprobante").ToListAsync();
            ViewBag.Tipos = new SelectList(tipos, "codigo", "descripcion", tipo);
            ViewBag.Numero = numero;
            ViewBag.Tipo = tipo;
            ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
            ViewBag.Hasta = hasta?.ToString("yyyy-MM-dd");
            ViewBag.EsPersonal = EsPersonal;
            ViewBag.Filtrado = !string.IsNullOrEmpty(numero) || !string.IsNullOrEmpty(tipo) || desde.HasValue || hasta.HasValue;
            return View(compras);
        }

        // GET: Comprobantes/Ver/{compraId}?numero=
        [HttpGet]
        public async Task<IActionResult> Ver(string? id, string? numero)
        {
            var (compra, resultado) = await CargarAsync(id, numero);
            if (resultado != null)
            {
                return resultado;
            }
            return View(compra);
        }

        // GET: Comprobantes/Imprimir/{compraId}?numero=  (window.print(): "Guardar como PDF")
        [HttpGet]
        public async Task<IActionResult> Imprimir(string? id, string? numero)
        {
            var (compra, resultado) = await CargarAsync(id, numero);
            if (resultado != null)
            {
                return resultado;
            }
            return View(compra);
        }

        private async Task<(Compra? compra, IActionResult? resultado)> CargarAsync(string? id, string? numero)
        {
            if (id == null || !ObjectId.TryParse(id, out _))
            {
                return (null, NotFound());
            }
            var compra = await _db.Compras.Find(c => c._id == id).FirstOrDefaultAsync();
            if (compra == null)
            {
                return (null, NotFound());
            }
            var reserva = await _db.Reservas.Find(r => r._id == compra.reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return (null, NotFound());
            }
            // RF-033: un pasajero nunca ve comprobantes ajenos
            if (!ServicioReservas.PuedeOperar(reserva, User))
            {
                return (null, Forbid());
            }

            Comprobante? seleccionado = string.IsNullOrWhiteSpace(numero)
                ? compra.comprobantes.OrderBy(c => c.idSql).FirstOrDefault()
                : compra.comprobantes.FirstOrDefault(c => c.numero == numero);
            if (seleccionado == null)
            {
                return (null, NotFound());
            }

            await DetalleReservaLoader.CargarAsync(_db, reserva);
            var titular = await _userManager.FindByIdAsync(reserva.usuarioId);
            reserva.TitularNombre = titular == null ? "" : ((titular.Nombres ?? "") + " " + (titular.Apellidos ?? "")).Trim();
            compra.ClienteNombre = reserva.TitularNombre.Length > 0 ? reserva.TitularNombre : (titular?.UserName ?? "");
            compra.Reserva = reserva;
            compra.ComprobanteSel = seleccionado;
            compra.Emisor = await _db.DatosEmisor.Find(FilterDefinition<DatosEmisor>.Empty).SortBy(e => e.idSql).FirstOrDefaultAsync();

            var catalogos = await _db.Catalogos.Find(c => c.tipo == "MetodoPago" || c.tipo == "MarcaTarjeta").ToListAsync();
            compra.NombresMetodo = catalogos.Where(c => c.tipo == "MetodoPago").ToDictionary(c => c.codigo, c => c.descripcion);
            compra.NombresMarca = catalogos.Where(c => c.tipo == "MarcaTarjeta").ToDictionary(c => c.codigo, c => c.descripcion);
            return (compra, null);
        }
    }
}
