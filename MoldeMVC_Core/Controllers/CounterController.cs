using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // MOD-09 (RF-038/039, DP-13): atencion asistida. Solo busca y enlaza a los modulos de
    // reservas, pagos y check-in; no accede a roles, flota ni reportes globales.
    [Authorize(Roles = "Superusuario,Administrador,Counter")]
    public class CounterController : Controller
    {
        private readonly AerolineaMongoContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public CounterController(AerolineaMongoContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        // GET: Counter
        public async Task<IActionResult> Index(string? q)
        {
            q = q?.Trim();
            ViewBag.Q = q;

            // Seguimiento de operaciones: vuelos de hoy y manana con ocupacion
            var hoy = DateTime.SpecifyKind(ServicioReservas.AhoraEcuador.Date, DateTimeKind.Utc);
            var fv = Builders<Vuelo>.Filter;
            var vuelos = await _context.Vuelos
                .Find(fv.Gte(v => v.fechaOperacion, hoy) & fv.Lte(v => v.fechaOperacion, hoy.AddDays(1)))
                .SortBy(v => v.fechaOperacion).ToListAsync();
            var ids = vuelos.Select(v => v._id).ToList();
            var ocupanVuelos = ids.Count == 0
                ? new List<Asignacion>()
                : await _context.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.In(a => a.vueloId, ids));
            Vuelo.CalcularOcupacion(vuelos, ocupanVuelos);
            ViewBag.VuelosHoy = vuelos.Where(v => v.fechaOperacion.Date == hoy).ToList();
            ViewBag.VuelosManana = vuelos.Where(v => v.fechaOperacion.Date != hoy).ToList();

            var resultado = new List<Reserva>();
            var pasajerosPorReserva = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(q))
            {
                var fr = Builders<Reserva>.Filter;
                var fa = Builders<Asignacion>.Filter;
                var fp = Builders<Pasajero>.Filter;
                var reservaIds = new HashSet<string>();
                var escapado = Regex.Escape(q);

                // por codigo de reserva
                var porCodigo = await _context.Reservas
                    .Find(fr.Regex(r => r.codigoReserva, new BsonRegularExpression("^" + escapado, "i")))
                    .Limit(50).ToListAsync();
                foreach (var r in porCodigo) reservaIds.Add(r._id);

                // por documento (o nombre) del pasajero
                var rx = new BsonRegularExpression(escapado, "i");
                var pasajeros = await _context.Pasajeros
                    .Find(fp.Eq(p => p.numeroDocumento, q) | fp.Regex(p => p.nombres, rx) | fp.Regex(p => p.apellidos, rx))
                    .Limit(50).ToListAsync();
                if (pasajeros.Count > 0)
                {
                    var pids = pasajeros.Select(p => p._id).ToList();
                    var asigs = await _context.Asignaciones.Find(fa.In(a => a.pasajeroId, pids)).ToListAsync();
                    foreach (var a in asigs) reservaIds.Add(a.reservaId);
                }

                // por nombre / usuario / correo del titular (SQL Server, Identity)
                var minusculas = q.ToLower();
                var titulares = await _userManager.Users
                    .Where(u => (u.UserName != null && u.UserName.ToLower().Contains(minusculas))
                             || (u.Email != null && u.Email.ToLower().Contains(minusculas))
                             || (u.Nombres != null && u.Nombres.ToLower().Contains(minusculas))
                             || (u.Apellidos != null && u.Apellidos.ToLower().Contains(minusculas)))
                    .Select(u => u.Id).Take(50).ToListAsync();
                if (titulares.Count > 0)
                {
                    var porTitular = await _context.Reservas.Find(fr.In(r => r.usuarioId, titulares)).Limit(100).ToListAsync();
                    foreach (var r in porTitular) reservaIds.Add(r._id);
                }

                if (reservaIds.Count > 0)
                {
                    var lista = reservaIds.ToList();
                    resultado = await _context.Reservas.Find(fr.In(r => r._id, lista))
                        .SortByDescending(r => r.fechaCreacion).Limit(50).ToListAsync();
                    var todasAsig = await _context.Asignaciones.Find(fa.In(a => a.reservaId, lista)).ToListAsync();
                    var pIds = todasAsig.Select(a => a.pasajeroId).Distinct().ToList();
                    var vIds = todasAsig.Select(a => a.vueloId).Distinct().ToList();
                    var pas = pIds.Count == 0 ? new List<Pasajero>() : await _context.Pasajeros.Find(fp.In(p => p._id, pIds)).ToListAsync();
                    var vue = vIds.Count == 0 ? new List<Vuelo>() : await _context.Vuelos.Find(fv.In(v => v._id, vIds)).ToListAsync();
                    var pasDic = pas.ToDictionary(p => p._id);
                    var vueDic = vue.ToDictionary(v => v._id);
                    var titularIds = resultado.Select(r => r.usuarioId).Where(u => !string.IsNullOrEmpty(u)).Distinct().ToList();
                    var titularesPorId = titularIds.Count == 0
                        ? new Dictionary<string, ApplicationUser>()
                        : (await _userManager.Users.Where(u => titularIds.Contains(u.Id)).ToListAsync()).ToDictionary(u => u.Id);

                    foreach (var r in resultado)
                    {
                        r.Asignaciones = todasAsig.Where(a => a.reservaId == r._id).ToList();
                        r.Vuelos = r.Asignaciones.Select(a => a.vueloId).Distinct()
                            .Where(vueDic.ContainsKey).Select(i => vueDic[i]).ToList();
                        titularesPorId.TryGetValue(r.usuarioId ?? "", out var titular);
                        var nombre = titular == null ? "" : ((titular.Nombres + " " + titular.Apellidos).Trim());
                        r.TitularNombre = titular == null ? "(sin titular)" : (nombre.Length > 0 ? nombre : titular.UserName ?? "");
                        pasajerosPorReserva[r._id] = string.Join(", ", r.Asignaciones.Select(a => a.pasajeroId).Distinct()
                            .Where(pasDic.ContainsKey).Select(i => pasDic[i].NombreCompleto + " (" + pasDic[i].numeroDocumento + ")"));
                    }
                }
            }

            ViewBag.PasajerosPorReserva = pasajerosPorReserva;
            return View(resultado);
        }
    }
}
