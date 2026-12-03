using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // MOD-06 (pantallas 11 y 12): compra y pago SIMULADO (DP-06, RF-025/026/029/030/034, RT-04).
    // Pago "PENDIENTE": no aplica en la simulacion (el resultado es siempre APROBADO o RECHAZADO).
    [Authorize]
    public class ComprasController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly ServicioReservas _servicio;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;

        public ComprasController(AerolineaMongoContext db, ServicioReservas servicio,
            UserManager<ApplicationUser> userManager, IConfiguration configuration)
        {
            _db = db;
            _servicio = servicio;
            _userManager = userManager;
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

            await _servicio.ProcesarExpiracionesAsync();
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }
            if (!ServicioReservas.PuedeOperar(reserva, User))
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

            var compra = await ObtenerOCrearCompraPendienteAsync(reserva, total);
            if (compra == null)
            {
                TempData["Error"] = "No se pudo preparar la compra. Inténtelo nuevamente.";
                return RedirectToAction(nameof(Confirmacion), new { reservaId });
            }
            if (compra.estado == "PAGADA" || compra.pagos.Any(p => p.estado == "APROBADO"))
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

            await _servicio.ProcesarExpiracionesAsync();
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }
            if (!ServicioReservas.PuedeOperar(reserva, User))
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
            if (compra.estado == "PAGADA" || compra.pagos.Any(p => p.estado == "APROBADO"))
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

            // ---------- Simulacion (DP-06): ultimos 4 digitos deciden ----------
            string sufijoRechazo = _configuration["SimPago:SufijoRechazo"] ?? "0000";
            string ultimos4 = numero.Substring(numero.Length - 4);
            bool aprobado = ultimos4 != sufijoRechazo;
            int intento = compra.pagos.Count + 1;
            int siguientePagoIdSql = await ServicioReservas.MaximoIdSqlEmbebidoAsync(_db.Compras, "pagos") + 1;

            var pago = new Pago
            {
                idSql = siguientePagoIdSql,
                fechaPago = DateTime.UtcNow,
                importe = total,
                estado = aprobado ? "APROBADO" : "RECHAZADO",
                metodoPago = form.metodoPagoCodigo!,
                marcaTarjeta = marca.codigo,
                ultimosCuatroDigitos = ultimos4,                  // nunca se guarda el numero completo ni el CVV
                nombreTitular = form.nombreTitularForm!.Trim().ToUpperInvariant(),
                codigoOperacion = "SIM-" + reserva.CodigoTexto + "-" + intento.ToString("00"),
                esSimulado = true,
                mensajeResultado = aprobado ? "Pago simulado aprobado." : "Pago simulado rechazado."
            };

            // Registro ATOMICO del intento: solo si la compra sigue PENDIENTE, con la misma clave de
            // idempotencia, sin pago aprobado y sin otro intento concurrente (mismo numero de pagos).
            var fc = Builders<Compra>.Filter;
            var filtro = fc.Eq(c => c._id, compra._id)
                       & fc.Eq(c => c.claveIdempotencia, form.claveIdempotencia)
                       & fc.Eq(c => c.estado, "PENDIENTE")
                       & fc.Size(c => c.pagos, compra.pagos.Count)
                       & fc.Not(fc.ElemMatch(c => c.pagos, p => p.estado == "APROBADO"));
            Compra? actualizada;
            try
            {
                actualizada = await _db.Compras.FindOneAndUpdateAsync(filtro,
                    Builders<Compra>.Update.Push(c => c.pagos, pago).Set(c => c.importe, total),
                    new FindOneAndUpdateOptions<Compra> { ReturnDocument = ReturnDocument.After });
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
                if (actual != null && (actual.estado == "PAGADA" || actual.pagos.Any(p => p.estado == "APROBADO")))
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

            var error = await ConfirmarCompraAsync(reserva, actualizada, pago);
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

            await _servicio.ProcesarExpiracionesAsync();
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }
            if (!ServicioReservas.PuedeOperar(reserva, User))
            {
                return Forbid();
            }

            await DetalleReservaLoader.CargarAsync(_db, reserva);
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
            if (reserva.estado != "PENDIENTE")
            {
                return "La reserva " + reserva.CodigoTexto + " ya no admite pagos (estado: " + reserva.EstadoTexto.ToLower() + ").";
            }
            if (reserva.fechaExpiracion.HasValue && reserva.fechaExpiracion.Value <= DateTime.UtcNow)
            {
                return "La reserva " + reserva.CodigoTexto + " expiró y ya no admite pagos.";
            }
            return null;
        }

        // Una compra principal por reserva: devuelve la vigente (PENDIENTE/PAGADA) o crea una PENDIENTE
        private async Task<Compra?> ObtenerOCrearCompraPendienteAsync(Reserva reserva, decimal total)
        {
            var existentes = await _db.Compras.Find(c => c.reservaId == reserva._id && c.estado != "ANULADA").ToListAsync();
            var vigente = existentes.FirstOrDefault(c => c.estado == "PAGADA") ?? existentes.OrderBy(c => c.idSql).FirstOrDefault();
            if (vigente != null)
            {
                if (vigente.estado == "PENDIENTE" && vigente.importe != total)
                {
                    await _db.Compras.UpdateOneAsync(c => c._id == vigente._id && c.estado == "PENDIENTE",
                        Builders<Compra>.Update.Set(c => c.importe, total));
                    vigente.importe = total;
                }
                return vigente;
            }

            var nueva = new Compra
            {
                _id = ObjectId.GenerateNewId().ToString(),
                reservaId = reserva._id,
                fechaCompra = DateTime.UtcNow,
                importe = total,
                moneda = "USD",
                estado = "PENDIENTE",
                claveIdempotencia = Guid.NewGuid().ToString()
            };
            bool insertada = false;
            for (int intento = 0; intento < 4 && !insertada; intento++)
            {
                nueva.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_db.Compras);
                try
                {
                    await _db.Compras.InsertOneAsync(nueva);
                    insertada = true;
                }
                catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey && intento < 3)
                {
                    // idSql repetido por concurrencia: se recalcula
                }
                catch (MongoException)
                {
                    return null;
                }
            }
            if (!insertada)
            {
                return null;
            }

            // Si otra solicitud creo otra compra a la vez, sobrevive la de menor idSql
            var todas = await _db.Compras.Find(c => c.reservaId == reserva._id && c.estado == "PENDIENTE").ToListAsync();
            var ganadora = todas.OrderBy(c => c.idSql).First();
            if (ganadora._id != nueva._id)
            {
                await _db.Compras.DeleteOneAsync(c => c._id == nueva._id && c.pagos.Count == 0);
                return ganadora;
            }
            return nueva;
        }

        // RG-06: compra PAGADA + comprobantes, reserva CONFIRMADA y asientos CONFIRMADA; compensa si algo falla (RNF-012)
        private async Task<string?> ConfirmarCompraAsync(Reserva reserva, Compra compra, Pago pago)
        {
            const string errorGenerico = "No se pudo completar su compra y no se realizó ningún cargo. Inténtelo nuevamente.";
            var fechaExpiracionOriginal = reserva.fechaExpiracion;
            bool compraActualizada = false, reservaActualizada = false;
            var numeros = new List<string>();

            try
            {
                // Numeracion DP-05: maximo existente del prefijo + 1
                int idSql = await ServicioReservas.MaximoIdSqlEmbebidoAsync(_db.Compras, "comprobantes") + 1;
                int maxCnf = await ServicioReservas.MaximoNumeroPrefijoAsync(_db.Compras, "CONFIRMACION", "CNF-");
                int maxFac = await ServicioReservas.MaximoNumeroPrefijoAsync(_db.Compras, "FACTURA", "ACAD-");
                var ahora = DateTime.UtcNow;
                var nuevos = new List<Comprobante>
                {
                    new Comprobante { idSql = idSql, tipo = "CONFIRMACION", numero = "CNF-" + (maxCnf + 1).ToString("D6"), fechaEmision = ahora, estado = "EMITIDO" },
                    new Comprobante { idSql = idSql + 1, tipo = "FACTURA", numero = "ACAD-" + (maxFac + 1).ToString("D6"), fechaEmision = ahora, estado = "EMITIDO" }
                };
                numeros = nuevos.Select(n => n.numero).ToList();

                var rc = await _db.Compras.UpdateOneAsync(
                    Builders<Compra>.Filter.Eq(c => c._id, compra._id) & Builders<Compra>.Filter.Eq(c => c.estado, "PENDIENTE"),
                    Builders<Compra>.Update.Set(c => c.estado, "PAGADA").PushEach(c => c.comprobantes, nuevos));
                if (rc.ModifiedCount == 0)
                {
                    throw new InvalidOperationException("compra");
                }
                compraActualizada = true;

                var rr = await _db.Reservas.UpdateOneAsync(
                    Builders<Reserva>.Filter.Eq(r => r._id, reserva._id) & Builders<Reserva>.Filter.Eq(r => r.estado, "PENDIENTE"),
                    Builders<Reserva>.Update.Set(r => r.estado, "CONFIRMADA").Set(r => r.fechaExpiracion, null));
                if (rr.ModifiedCount == 0)
                {
                    throw new InvalidOperationException("reserva");
                }
                reservaActualizada = true;

                var ra = await _db.Asignaciones.UpdateManyAsync(
                    Builders<Asignacion>.Filter.Eq(a => a.reservaId, reserva._id) & Builders<Asignacion>.Filter.Eq(a => a.estado, "PENDIENTE"),
                    Builders<Asignacion>.Update.Set(a => a.estado, "CONFIRMADA"));
                if (ra.ModifiedCount == 0)
                {
                    throw new InvalidOperationException("asignaciones");
                }
                return null;
            }
            catch (Exception)
            {
                await CompensarAsync(reserva, compra, pago, numeros, compraActualizada, reservaActualizada, fechaExpiracionOriginal);
                return errorGenerico;
            }
        }

        private async Task CompensarAsync(Reserva reserva, Compra compra, Pago pago, List<string> numeros,
            bool compraActualizada, bool reservaActualizada, DateTime? fechaExpiracionOriginal)
        {
            try
            {
                if (reservaActualizada)
                {
                    await _db.Asignaciones.UpdateManyAsync(
                        Builders<Asignacion>.Filter.Eq(a => a.reservaId, reserva._id)
                        & Builders<Asignacion>.Filter.Eq(a => a.estado, "CONFIRMADA")
                        & Builders<Asignacion>.Filter.Eq(a => a.checkIn, null),
                        Builders<Asignacion>.Update.Set(a => a.estado, "PENDIENTE"));
                    await _db.Reservas.UpdateOneAsync(
                        Builders<Reserva>.Filter.Eq(r => r._id, reserva._id) & Builders<Reserva>.Filter.Eq(r => r.estado, "CONFIRMADA"),
                        Builders<Reserva>.Update.Set(r => r.estado, "PENDIENTE").Set(r => r.fechaExpiracion, fechaExpiracionOriginal));
                }
                if (compraActualizada)
                {
                    await _db.Compras.UpdateOneAsync(
                        Builders<Compra>.Filter.Eq(c => c._id, compra._id),
                        Builders<Compra>.Update.Set(c => c.estado, "PENDIENTE")
                            .PullFilter(c => c.comprobantes, Builders<Comprobante>.Filter.In(x => x.numero, numeros)));
                }
                // El cobro simulado queda reversado: no se considera pagado
                await _db.Compras.UpdateOneAsync(
                    Builders<Compra>.Filter.Eq(c => c._id, compra._id),
                    Builders<Compra>.Update
                        .Set("pagos.$[p].estado", "REVERSADO")
                        .Set("pagos.$[p].mensajeResultado", "Pago simulado reversado: no se pudo confirmar la reserva."),
                    new UpdateOptions
                    {
                        ArrayFilters = new[] { new BsonDocumentArrayFilterDefinition<BsonDocument>(new BsonDocument("p.codigoOperacion", pago.codigoOperacion)) }
                    });
            }
            catch (MongoException)
            {
                // Ultimo recurso: no hay mas que hacer sin transacciones; el estado se reconcilia al consultar
            }
        }


        private async Task PrepararVistaPagoAsync(Compra compra, Reserva reserva)
        {
            await DetalleReservaLoader.CargarAsync(_db, reserva);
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

    // Carga los textos de asignaciones y vuelos de una reserva para mostrarlos (compartido por Compras, Comprobantes y CheckIn)
    public static class DetalleReservaLoader
    {
        public static async Task CargarAsync(AerolineaMongoContext db, Reserva reserva)
        {
            var asignaciones = await db.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
            var pasajeroIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();
            var pasajeros = pasajeroIds.Count == 0
                ? new Dictionary<string, Pasajero>()
                : (await db.Pasajeros.Find(p => pasajeroIds.Contains(p._id)).ToListAsync()).ToDictionary(p => p._id);
            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count == 0
                ? new Dictionary<string, Vuelo>()
                : (await db.Vuelos.Find(v => vueloIds.Contains(v._id)).ToListAsync()).ToDictionary(v => v._id);
            var aeronaveIds = vuelos.Values.Where(v => v.aeronave != null).Select(v => v.aeronave!.aeronaveId).Distinct().ToList();
            var aeronaves = aeronaveIds.Count == 0
                ? new Dictionary<string, Aeronave>()
                : (await db.Aeronaves.Find(a => aeronaveIds.Contains(a._id)).ToListAsync()).ToDictionary(a => a._id);

            foreach (var a in asignaciones)
            {
                if (pasajeros.TryGetValue(a.pasajeroId, out var p))
                {
                    a.PasajeroTexto = p.NombreCompleto + " (" + p.numeroDocumento + ")";
                }
                if (vuelos.TryGetValue(a.vueloId, out var v))
                {
                    a.VueloTexto = "VIP" + v.idSql.ToString("D5");
                    a.RutaTexto = v.RutaTexto;
                    a.HorarioTexto = v.FechaTexto + " " + v.HorarioTexto;
                    if (v.aeronave != null && aeronaves.TryGetValue(v.aeronave.aeronaveId, out var aero))
                    {
                        a.CodigoAsiento = aero.asientos.FirstOrDefault(s => s.numeroAsiento == a.numeroAsiento)?.codigo;
                    }
                }
            }

            reserva.Asignaciones = asignaciones.OrderBy(a => a.vueloId).ThenBy(a => a.numeroAsiento).ToList();
            reserva.Vuelos = reserva.Asignaciones.Select(a => a.vueloId).Distinct()
                .Where(vuelos.ContainsKey).Select(id => vuelos[id])
                .OrderBy(v => ServicioReservas.SalidaUtc(v)).ToList();
        }
    }
}
