using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    // MOD-06 (pantallas 11 y 12): compra y pago SIMULADO (DP-06, RF-025/026/029/030/034, RT-04).
    // Pago "PENDIENTE": no aplica en la simulacion (el resultado es siempre APROBADO o RECHAZADO).
    [Authorize]
    public class ComprasController : Controller
    {
        private readonly AerolineaMongoContext _db;        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;

        public ComprasController(AerolineaMongoContext db,
            UserManager<ApplicationUser> userManager, IConfiguration configuration)
        {
            _db = db;            _userManager = userManager;
            _configuration = configuration;
        }

        private static readonly string[] EstadosActivos = { "PENDIENTE", "CONFIRMADA" };

        // ============================================================
        // Pantalla 11: pagar
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Pagar(string? reservaId)
        {
            if (reservaId == null || !ObjectId.TryParse(reservaId, out _))
            {
                return NotFound();
            }

            await Reserva.ProcesarExpiracionesAsync(_db);
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }
            if (!reserva.PuedeOperar(User))
            {
                return Forbid();
            }

            // DP-07: solo una reserva PENDIENTE y no expirada admite pago
            var motivo = MotivoNoPagable(reserva);
            if (motivo != null)
            {
                TempData["Error"] = motivo;
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }

            var asignaciones = await _db.Asignaciones
                .Find(a => a.reservaId == reservaId && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA")).ToListAsync();
            if (asignaciones.Count == 0)
            {
                TempData["Error"] = "La reserva no tiene asientos activos para pagar.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }
            decimal total = asignaciones.Sum(a => a.importeTramo);   // DP-04: calculado en el servidor

            var compra = await Compra.ObtenerOCrearPendienteAsync(_db, reserva, total);
            if (compra == null)
            {
                TempData["Error"] = "No se pudo preparar la compra. Inténtelo nuevamente.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }
            if (compra.YaPagada)
            {
                TempData["Mensaje"] = "Esta compra ya fue pagada. No se realizó ningún cobro adicional.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }

            compra.metodoPagoCodigo = "TARJETA_CREDITO";
            await PrepararVistaPagoAsync(compra, reserva);
            return View(compra);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pagar(string? reservaId,
            [Bind("_id,claveIdempotencia,numeroTarjeta,nombreTitularForm,vencimiento,cvv,metodoPagoCodigo")] Compra form)
        {
            if (reservaId == null || !ObjectId.TryParse(reservaId, out _))
            {
                return NotFound();
            }

            await Reserva.ProcesarExpiracionesAsync(_db);
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }
            if (!reserva.PuedeOperar(User))
            {
                return Forbid();
            }

            var compra = string.IsNullOrEmpty(form._id) || !ObjectId.TryParse(form._id, out _)
                ? null
                : await _db.Compras.Find(c => c._id == form._id && c.reservaId == reservaId).FirstOrDefaultAsync();
            if (compra == null || compra.claveIdempotencia != form.claveIdempotencia)
            {
                TempData["Error"] = "La sesión de pago no es válida. Inicie el pago nuevamente.";
                return RedirectToAction(nameof(Pagar), new { reservaId });
            }

            // RF-034 / CP-028: nunca se cobra dos veces
            if (compra.YaPagada)
            {
                TempData["Mensaje"] = "Esta compra ya fue pagada. No se realizó ningún cobro adicional.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }

            var motivo = MotivoNoPagable(reserva);
            if (motivo != null)
            {
                TempData["Error"] = motivo;
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }

            var asignaciones = await _db.Asignaciones
                .Find(a => a.reservaId == reservaId && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA")).ToListAsync();
            if (asignaciones.Count == 0)
            {
                TempData["Error"] = "La reserva no tiene asientos activos para pagar.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }
            decimal total = asignaciones.Sum(a => a.importeTramo);

            // ---------- Validaciones del servidor (DP-06) ----------
            var marcas = await _db.Catalogos.Find(c => c.tipo == "MarcaTarjeta" && c.activa == true).ToListAsync();
            var metodos = await _db.Catalogos.Find(c => c.tipo == "MetodoPago" && c.activo == true).ToListAsync();
            var numero = (form.numeroTarjeta ?? "").Replace(" ", "").Replace("-", "");
            Catalogo? marca = null;

            if (!string.IsNullOrEmpty(form.metodoPagoCodigo) && !metodos.Any(m => m.codigo == form.metodoPagoCodigo))
            {
                ModelState.AddModelError(nameof(Compra.metodoPagoCodigo), "Seleccione un método de pago válido.");
            }
            if (ModelState.GetFieldValidationState(nameof(Compra.numeroTarjeta)) != Microsoft.AspNetCore.Mvc.ModelBinding.ModelValidationState.Invalid
                && numero.Length > 0)
            {
                if (!ReglasTarjeta.LuhnValido(numero))
                {
                    ModelState.AddModelError(nameof(Compra.numeroTarjeta), "El número de tarjeta no es válido.");
                }
                else
                {
                    marca = ReglasTarjeta.DetectarMarca(numero, marcas);
                    if (marca == null)
                    {
                        ModelState.AddModelError(nameof(Compra.numeroTarjeta), "La marca de la tarjeta no es admitida.");
                    }
                    else
                    {
                        if (numero.Length != marca.longitudNumero)
                        {
                            ModelState.AddModelError(nameof(Compra.numeroTarjeta),
                                "El número debe tener " + marca.longitudNumero + " dígitos para " + marca.descripcion + ".");
                        }
                        if (!string.IsNullOrEmpty(form.cvv) && form.cvv.Length != marca.longitudCodigoSeguridad)
                        {
                            ModelState.AddModelError(nameof(Compra.cvv),
                                "El código de seguridad debe tener " + marca.longitudCodigoSeguridad + " dígitos para " + marca.descripcion + ".");
                        }
                    }
                }
            }
            if (ModelState.GetFieldValidationState(nameof(Compra.vencimiento)) != Microsoft.AspNetCore.Mvc.ModelBinding.ModelValidationState.Invalid
                && !string.IsNullOrEmpty(form.vencimiento) && !ReglasTarjeta.VencimientoVigente(form.vencimiento, DateTime.UtcNow))
            {
                ModelState.AddModelError(nameof(Compra.vencimiento), "La tarjeta está vencida.");
            }

            if (!ModelState.IsValid || marca == null)
            {
                // Nunca se reenvian el numero ni el CVV a la vista
                ModelState.Remove(nameof(Compra.numeroTarjeta));
                ModelState.Remove(nameof(Compra.cvv));
                compra.metodoPagoCodigo = form.metodoPagoCodigo;
                compra.nombreTitularForm = form.nombreTitularForm;
                compra.vencimiento = form.vencimiento;
                await PrepararVistaPagoAsync(compra, reserva);
                return View(compra);
            }

            // ---------- Simulacion (DP-06): la logica vive en la clase parcial Compra ----------
            string sufijoRechazo = _configuration["SimPago:SufijoRechazo"] ?? Compra.SufijoRechazoPorDefecto;
            int siguientePagoIdSql = await Compra.MaximoIdSqlEmbebidoAsync(_db.Compras, "pagos") + 1;
            compra.metodoPagoCodigo = form.metodoPagoCodigo;
            compra.nombreTitularForm = form.nombreTitularForm;
            var pago = compra.CrearPagoSimulado(reserva, siguientePagoIdSql, total, numero, marca, sufijoRechazo);
            bool aprobado = pago.estado == "APROBADO";

            Compra? actualizada;
            try
            {
                actualizada = await Compra.RegistrarIntentoPagoAsync(_db, compra, form.claveIdempotencia, pago, total);
            }
            catch (MongoException)
            {
                TempData["Error"] = "No se pudo registrar el pago. Inténtelo nuevamente.";
                return RedirectToAction(nameof(Pagar), new { reservaId });
            }

            if (actualizada == null)
            {
                // Otra solicitud ya proceso esta compra
                var actual = await _db.Compras.Find(c => c._id == compra._id).FirstOrDefaultAsync();
                if (actual != null && actual.YaPagada)
                {
                    TempData["Mensaje"] = "Esta compra ya fue pagada. No se realizó ningún cobro adicional.";
                    return RedirectToAction(nameof(Confirmacion), new { reservaId });
                }
                TempData["Error"] = "Su pago ya se estaba procesando. Revise el resultado antes de reintentar.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }

            if (!aprobado)
            {
                // RT-04: la reserva NO se considera pagada; la compra sigue PENDIENTE y se puede reintentar
                TempData["Error"] = "No pudimos procesar su pago. Verifique los datos de su tarjeta o utilice otra forma de pago. Su reserva sigue pendiente.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }

            var error = await Compra.ConfirmarAsync(_db, reserva, actualizada, pago);
            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Pagar), new { reservaId });
            }

            TempData["Mensaje"] = "Pago aprobado. Reserva " + reserva.CodigoTexto + " confirmada (operación " + pago.codigoOperacion + ").";
            return RedirectToAction(nameof(Confirmacion), new { reservaId });
        }

        // ============================================================
        // Pantalla 12: confirmacion (resultado real persistido)
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Confirmacion(string? reservaId)
        {
            if (reservaId == null || !ObjectId.TryParse(reservaId, out _))
            {
                return NotFound();
            }

            await Reserva.ProcesarExpiracionesAsync(_db);
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }
            if (!reserva.PuedeOperar(User))
            {
                return Forbid();
            }

            await reserva.CargarDetalleAsync(_db);
            var compras = await _db.Compras.Find(c => c.reservaId == reservaId).ToListAsync();
            var compra = compras.FirstOrDefault(c => c.estado == "PAGADA")
                ?? compras.OrderByDescending(c => c.fechaCompra).FirstOrDefault();
            if (compra == null)
            {
                compra = new Compra
                {
                    _id = "",
                    reservaId = reservaId,
                    estado = "SIN_COMPRA",
                    moneda = "USD",
                    importe = reserva.Asignaciones.Where(a => a.Activa).Sum(a => a.importeTramo),
                    fechaCompra = reserva.fechaCreacion
                };
            }
            compra.Reserva = reserva;
            var titular = await _userManager.FindByIdAsync(reserva.usuarioId);
            reserva.TitularNombre = titular == null ? "" : (((titular.Nombres ?? "") + " " + (titular.Apellidos ?? "")).Trim());
            await CargarNombresCatalogoAsync(compra);

            var ultimo = compra.UltimoPago;
            if (compra.Pagada)
            {
                compra.TipoMensaje = "success";
                compra.Mensaje = "Compra de la reserva " + reserva.CodigoTexto + " pagada. Pago simulado aprobado" +
                    (ultimo != null ? " (operación " + ultimo.codigoOperacion + ")." : ".");
            }
            else if (reserva.estado == "PENDIENTE" && ultimo != null && ultimo.estado == "RECHAZADO")
            {
                compra.TipoMensaje = "danger";
                compra.Mensaje = "El pago fue rechazado. La reserva sigue pendiente de pago y puede reintentar.";
            }
            else if (reserva.estado == "PENDIENTE")
            {
                compra.TipoMensaje = "info";
                compra.Mensaje = "Reserva " + reserva.CodigoTexto + " registrada. La compra continúa pendiente de pago.";
            }
            else
            {
                compra.TipoMensaje = "secondary";
                compra.Mensaje = "La reserva " + reserva.CodigoTexto + " está en estado " + reserva.EstadoTexto.ToLower() + ".";
            }

            return View(compra);
        }

        // ============================================================
        // Auxiliares
        // ============================================================

        // DP-07: null = se puede pagar
        private static string? MotivoNoPagable(Reserva reserva)
        {
            return reserva.MotivoNoPagable(DateTime.UtcNow);
        }

        private async Task PrepararVistaPagoAsync(Compra compra, Reserva reserva)
        {
            await reserva.CargarDetalleAsync(_db);
            compra.Reserva = reserva;
            ViewBag.Metodos = await _db.Catalogos.Find(c => c.tipo == "MetodoPago" && c.activo == true).ToListAsync();
            ViewBag.Marcas = await _db.Catalogos.Find(c => c.tipo == "MarcaTarjeta" && c.activa == true).ToListAsync();
        }

        private async Task CargarNombresCatalogoAsync(Compra compra)
        {
            var catalogos = await _db.Catalogos.Find(c => c.tipo == "MetodoPago" || c.tipo == "MarcaTarjeta").ToListAsync();
            compra.NombresMetodo = catalogos.Where(c => c.tipo == "MetodoPago").ToDictionary(c => c.codigo, c => c.descripcion);
            compra.NombresMarca = catalogos.Where(c => c.tipo == "MarcaTarjeta").ToDictionary(c => c.codigo, c => c.descripcion);
        }
    }
}
