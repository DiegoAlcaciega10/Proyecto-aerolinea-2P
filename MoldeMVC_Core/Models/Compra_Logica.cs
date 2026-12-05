using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using MoldeMVC_Core.Data;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Compra: campos del formulario de pago, calculos de texto y Metadata.
    // La vista de pago usa la propia entidad como modelo (sin ViewModels).
    [ModelMetadataType(typeof(CompraMetadata))]
    public partial class Compra
    {
        // ---------- CAMPOS DEL FORMULARIO DE PAGO (no se guardan en MongoDB) ----------
        // El numero completo y el CVV viajan solo en la peticion: jamas se persisten (DP-06).
        [BsonIgnore]
        public string? numeroTarjeta { get; set; }

        [BsonIgnore]
        public string? nombreTitularForm { get; set; }

        [BsonIgnore]
        public string? vencimiento { get; set; }

        [BsonIgnore]
        public string? cvv { get; set; }

        [BsonIgnore]
        public string? metodoPagoCodigo { get; set; }

        // ---------- DATOS CARGADOS POR EL CONTROLADOR PARA MOSTRAR ----------
        [BsonIgnore, ValidateNever]
        public Reserva? Reserva { get; set; }

        [BsonIgnore, ValidateNever]
        public DatosEmisor? Emisor { get; set; }

        [BsonIgnore, ValidateNever]
        public string ClienteNombre { get; set; } = "";

        // Comprobante seleccionado (Ver / Imprimir)
        [BsonIgnore, ValidateNever]
        public Comprobante? ComprobanteSel { get; set; }

        // Comprobantes que cumplen los filtros del listado
        [BsonIgnore, ValidateNever]
        public List<Comprobante> ComprobantesVista { get; set; } = new();

        // Mensaje de resultado para la pantalla de confirmacion
        [BsonIgnore, ValidateNever]
        public string Mensaje { get; set; } = "";

        [BsonIgnore, ValidateNever]
        public string TipoMensaje { get; set; } = "info";

        // Catalogos para mostrar nombres (codigo -> descripcion)
        [BsonIgnore, ValidateNever]
        public Dictionary<string, string> NombresMetodo { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public Dictionary<string, string> NombresMarca { get; set; } = new();

        // ---------- CALCULOS ----------
        [BsonIgnore, ValidateNever]
        public bool Pagada => estado == "PAGADA";

        [BsonIgnore, ValidateNever]
        public Pago? UltimoPago => pagos.Count == 0 ? null : pagos[pagos.Count - 1];

        [BsonIgnore, ValidateNever]
        public int IntentoActual => pagos.Count + 1;

        [BsonIgnore, ValidateNever]
        public bool PuedePagar => estado == "PENDIENTE" && Reserva != null && Reserva.estado == "PENDIENTE";

        [BsonIgnore, ValidateNever]
        public string TotalTexto => importe.ToString("N2", CultureInfo.InvariantCulture) + " " + (string.IsNullOrEmpty(moneda) ? "USD" : moneda);

        [BsonIgnore, ValidateNever]
        public string EstadoTexto => estado switch
        {
            "PENDIENTE" => "Pendiente de pago",
            "PAGADA" => "Pagada",
            "ANULADA" => "Anulada",
            "SIN_COMPRA" => "Sin compra",
            _ => estado
        };

        [BsonIgnore, ValidateNever]
        public string ClaseEstado => estado switch
        {
            "PENDIENTE" => "text-bg-warning",
            "PAGADA" => "text-bg-success",
            "ANULADA" => "text-bg-secondary",
            _ => "text-bg-light"
        };

        [BsonIgnore, ValidateNever]
        public string FechaCompraTexto => fechaCompra.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string MetodoTexto
        {
            get
            {
                var p = UltimoPago;
                if (p == null)
                {
                    return "";
                }
                var metodo = NombresMetodo.GetValueOrDefault(p.metodoPago, p.metodoPago).Replace(" (simulación académica)", "");
                var marca = NombresMarca.GetValueOrDefault(p.marcaTarjeta, p.marcaTarjeta);
                return metodo + " · " + marca + " **** " + p.ultimosCuatroDigitos;
            }
        }

        public static string TipoComprobanteTexto(string tipo) => tipo switch
        {
            "CONFIRMACION" => "Confirmación de compra",
            "FACTURA" => "Comprobante de venta (académico)",
            "NOTA_CREDITO" => "Nota de crédito (académica)",
            _ => tipo
        };

        // =====================================================================
        // LOGICA DE NEGOCIO: compra, pago simulado y comprobantes (MongoDB, async)
        // =====================================================================

        // DP-06: el pago simulado se aprueba salvo que la tarjeta termine en este sufijo
        public const string SufijoRechazoPorDefecto = "0000";

        // RF-034: la compra ya tiene un pago aprobado (no se vuelve a cobrar)
        [BsonIgnore, ValidateNever]
        public bool YaPagada => estado == "PAGADA" || pagos.Any(p => p.estado == "APROBADO");

        // Una compra principal por reserva (11.3.10): devuelve la vigente (PENDIENTE/PAGADA) o crea una PENDIENTE
        public static async Task<Compra?> ObtenerOCrearPendienteAsync(AerolineaMongoContext db, Reserva reserva, decimal total)
        {
            var existentes = await db.Compras.Find(c => c.reservaId == reserva._id && c.estado != "ANULADA").ToListAsync();
            var vigente = existentes.FirstOrDefault(c => c.estado == "PAGADA") ?? existentes.OrderBy(c => c.idSql).FirstOrDefault();
            if (vigente != null)
            {
                if (vigente.estado == "PENDIENTE" && vigente.importe != total)
                {
                    await db.Compras.UpdateOneAsync(c => c._id == vigente._id && c.estado == "PENDIENTE",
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
                nueva.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(db.Compras);
                try
                {
                    await db.Compras.InsertOneAsync(nueva);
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
            var todas = await db.Compras.Find(c => c.reservaId == reserva._id && c.estado == "PENDIENTE").ToListAsync();
            var ganadora = todas.OrderBy(c => c.idSql).First();
            if (ganadora._id != nueva._id)
            {
                await db.Compras.DeleteOneAsync(c => c._id == nueva._id && c.pagos.Count == 0);
                return ganadora;
            }
            return nueva;
        }

        // DP-06: arma el intento de pago simulado. Los ultimos 4 digitos deciden el resultado.
        // Nunca se guarda el numero completo ni el CVV (RNF-018).
        public Pago CrearPagoSimulado(Reserva reserva, int idSql, decimal total, string numeroLimpio,
            Catalogo marca, string sufijoRechazo)
        {
            string ultimos4 = numeroLimpio.Substring(numeroLimpio.Length - 4);
            bool aprobado = ultimos4 != sufijoRechazo;
            int intento = pagos.Count + 1;
            return new Pago
            {
                idSql = idSql,
                fechaPago = DateTime.UtcNow,
                importe = total,
                estado = aprobado ? "APROBADO" : "RECHAZADO",
                metodoPago = metodoPagoCodigo!,
                marcaTarjeta = marca.codigo,
                ultimosCuatroDigitos = ultimos4,
                nombreTitular = (nombreTitularForm ?? "").Trim().ToUpperInvariant(),
                codigoOperacion = "SIM-" + reserva.CodigoTexto + "-" + intento.ToString("00"),
                esSimulado = true,
                mensajeResultado = aprobado ? "Pago simulado aprobado." : "Pago simulado rechazado."
            };
        }

        // Registro ATOMICO del intento (RF-034, CP-028): solo si la compra sigue PENDIENTE, con la misma
        // clave de idempotencia, sin pago aprobado y sin otro intento concurrente (mismo numero de pagos).
        // Devuelve la compra actualizada o null si otra solicitud ya la proceso.
        public static async Task<Compra?> RegistrarIntentoPagoAsync(AerolineaMongoContext db, Compra compra,
            string claveIdempotencia, Pago pago, decimal total)
        {
            var fc = Builders<Compra>.Filter;
            var filtro = fc.Eq(c => c._id, compra._id)
                       & fc.Eq(c => c.claveIdempotencia, claveIdempotencia)
                       & fc.Eq(c => c.estado, "PENDIENTE")
                       & fc.Size(c => c.pagos, compra.pagos.Count)
                       & fc.Not(fc.ElemMatch(c => c.pagos, p => p.estado == "APROBADO"));
            return await db.Compras.FindOneAndUpdateAsync(filtro,
                Builders<Compra>.Update.Push(c => c.pagos, pago).Set(c => c.importe, total),
                new FindOneAndUpdateOptions<Compra> { ReturnDocument = ReturnDocument.After });
        }

        // RG-06: compra PAGADA + comprobantes, reserva CONFIRMADA y asientos CONFIRMADA.
        // Si algo falla se compensa (RNF-012). Devuelve el error o null.
        public static async Task<string?> ConfirmarAsync(AerolineaMongoContext db, Reserva reserva, Compra compra, Pago pago)
        {
            const string errorGenerico = "No se pudo completar su compra y no se realizó ningún cargo. Inténtelo nuevamente.";
            var fechaExpiracionOriginal = reserva.fechaExpiracion;
            bool compraActualizada = false, reservaActualizada = false;
            var numeros = new List<string>();

            try
            {
                // Numeracion DP-05: maximo existente del prefijo + 1
                int idSql = await MaximoIdSqlEmbebidoAsync(db.Compras, "comprobantes") + 1;
                int maxCnf = await MaximoNumeroPrefijoAsync(db.Compras, "CONFIRMACION", "CNF-");
                int maxFac = await MaximoNumeroPrefijoAsync(db.Compras, "FACTURA", "ACAD-");
                var ahora = DateTime.UtcNow;
                var nuevos = new List<Comprobante>
                {
                    new Comprobante { idSql = idSql, tipo = "CONFIRMACION", numero = "CNF-" + (maxCnf + 1).ToString("D6"), fechaEmision = ahora, estado = "EMITIDO" },
                    new Comprobante { idSql = idSql + 1, tipo = "FACTURA", numero = "ACAD-" + (maxFac + 1).ToString("D6"), fechaEmision = ahora, estado = "EMITIDO" }
                };
                numeros = nuevos.Select(n => n.numero).ToList();

                var rc = await db.Compras.UpdateOneAsync(
                    Builders<Compra>.Filter.Eq(c => c._id, compra._id) & Builders<Compra>.Filter.Eq(c => c.estado, "PENDIENTE"),
                    Builders<Compra>.Update.Set(c => c.estado, "PAGADA").PushEach(c => c.comprobantes, nuevos));
                if (rc.ModifiedCount == 0)
                {
                    throw new InvalidOperationException("compra");
                }
                compraActualizada = true;

                var rr = await db.Reservas.UpdateOneAsync(
                    Builders<Reserva>.Filter.Eq(r => r._id, reserva._id) & Builders<Reserva>.Filter.Eq(r => r.estado, "PENDIENTE"),
                    Builders<Reserva>.Update.Set(r => r.estado, "CONFIRMADA").Set(r => r.fechaExpiracion, null));
                if (rr.ModifiedCount == 0)
                {
                    throw new InvalidOperationException("reserva");
                }
                reservaActualizada = true;

                var ra = await db.Asignaciones.UpdateManyAsync(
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
                await CompensarConfirmacionAsync(db, reserva, compra, pago, numeros, compraActualizada, reservaActualizada, fechaExpiracionOriginal);
                return errorGenerico;
            }
        }

        private static async Task CompensarConfirmacionAsync(AerolineaMongoContext db, Reserva reserva, Compra compra, Pago pago,
            List<string> numeros, bool compraActualizada, bool reservaActualizada, DateTime? fechaExpiracionOriginal)
        {
            try
            {
                if (reservaActualizada)
                {
                    await db.Asignaciones.UpdateManyAsync(
                        Builders<Asignacion>.Filter.Eq(a => a.reservaId, reserva._id)
                        & Builders<Asignacion>.Filter.Eq(a => a.estado, "CONFIRMADA")
                        & Builders<Asignacion>.Filter.Eq(a => a.checkIn, null),
                        Builders<Asignacion>.Update.Set(a => a.estado, "PENDIENTE"));
                    await db.Reservas.UpdateOneAsync(
                        Builders<Reserva>.Filter.Eq(r => r._id, reserva._id) & Builders<Reserva>.Filter.Eq(r => r.estado, "CONFIRMADA"),
                        Builders<Reserva>.Update.Set(r => r.estado, "PENDIENTE").Set(r => r.fechaExpiracion, fechaExpiracionOriginal));
                }
                if (compraActualizada)
                {
                    await db.Compras.UpdateOneAsync(
                        Builders<Compra>.Filter.Eq(c => c._id, compra._id),
                        Builders<Compra>.Update.Set(c => c.estado, "PENDIENTE")
                            .PullFilter(c => c.comprobantes, Builders<Comprobante>.Filter.In(x => x.numero, numeros)));
                }
                // El cobro simulado queda reversado: no se considera pagado
                await db.Compras.UpdateOneAsync(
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
                // Ultimo recurso: sin transacciones; el estado se reconcilia al consultar
            }
        }

        // Cancelacion de reserva: compra pendiente -> ANULADA; pagada -> ANULADA + pago REVERSADO + NOTA_CREDITO
        public static async Task AnularPorCancelacionAsync(AerolineaMongoContext db, string reservaId)
        {
            await db.Compras.UpdateManyAsync(
                Builders<Compra>.Filter.Eq(c => c.reservaId, reservaId) & Builders<Compra>.Filter.Eq(c => c.estado, "PENDIENTE"),
                Builders<Compra>.Update.Set(c => c.estado, "ANULADA"));

            var pagada = await db.Compras.Find(c => c.reservaId == reservaId && c.estado == "PAGADA").FirstOrDefaultAsync();
            if (pagada == null)
            {
                return;
            }
            foreach (var pago in pagada.pagos.Where(p => p.estado == "APROBADO"))
            {
                pago.estado = "REVERSADO";
                pago.mensajeResultado = "Pago simulado reversado por cancelación.";
            }
            foreach (var comp in pagada.comprobantes.Where(c => c.tipo == "CONFIRMACION" && c.estado == "EMITIDO"))
            {
                comp.estado = "ANULADO";
            }

            int siguienteIdSql = await MaximoIdSqlEmbebidoAsync(db.Compras, "comprobantes") + 1;
            const string prefijo = "NC-ACAD-";
            int maximo = await MaximoNumeroPrefijoAsync(db.Compras, "NOTA_CREDITO", prefijo);

            pagada.comprobantes.Add(new Comprobante
            {
                idSql = siguienteIdSql,
                tipo = "NOTA_CREDITO",
                numero = prefijo + (maximo + 1).ToString("D6"),
                fechaEmision = DateTime.UtcNow,
                estado = "EMITIDO"
            });
            pagada.estado = "ANULADA";
            await db.Compras.ReplaceOneAsync(c => c._id == pagada._id, pagada);
        }

        // Maximo idSql de un arreglo embebido (p. ej. pagos, comprobantes); 0 si no hay
        public static async Task<int> MaximoIdSqlEmbebidoAsync<T>(IMongoCollection<T> coleccion, string arreglo)
        {
            var r = await coleccion.Aggregate()
                .Unwind(arreglo)
                .Group(new BsonDocument { { "_id", BsonNull.Value }, { "max", new BsonDocument("$max", "$" + arreglo + ".idSql") } })
                .FirstOrDefaultAsync();
            return r == null || !r.Contains("max") || r["max"].IsBsonNull ? 0 : r["max"].ToInt32();
        }

        // Maximo numero consecutivo de los comprobantes de un tipo con prefijo (ej. CNF-000012 -> 12); 0 si no hay
        public static async Task<int> MaximoNumeroPrefijoAsync(IMongoCollection<Compra> coleccion, string tipo, string prefijo)
        {
            var r = await coleccion.Aggregate()
                .Unwind("comprobantes")
                .Match(new BsonDocument { { "comprobantes.tipo", tipo }, { "comprobantes.numero", new BsonDocument("$regex", "^" + System.Text.RegularExpressions.Regex.Escape(prefijo) + "[0-9]+$") } })
                .Project(new BsonDocument { { "_id", 0 }, { "numero", "$comprobantes.numero" } })
                .ToListAsync();
            return r.Select(d => int.Parse(d["numero"].AsString.Substring(prefijo.Length))).DefaultIfEmpty(0).Max();
        }
    }

    // ---------- METADATA ----------
    public class CompraMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [ValidateNever] public int idSql { get; set; }
        [ValidateNever] public string reservaId { get; set; } = default!;
        [ValidateNever] public DateTime fechaCompra { get; set; }
        [ValidateNever] public decimal importe { get; set; }
        [ValidateNever] public string moneda { get; set; } = default!;
        [ValidateNever] public string estado { get; set; } = default!;
        [ValidateNever] public string claveIdempotencia { get; set; } = default!;
        [ValidateNever] public List<Pago> pagos { get; set; } = new();
        [ValidateNever] public List<Comprobante> comprobantes { get; set; } = new();

        [Display(Name = "Método de pago")]
        [Required(ErrorMessage = "Seleccione el método de pago.")]
        public string? metodoPagoCodigo { get; set; }

        [Display(Name = "Número de tarjeta")]
        [Required(ErrorMessage = "Ingrese el número de la tarjeta.")]
        [RegularExpression(@"^\d{12,19}$", ErrorMessage = "El número de tarjeta debe tener solo dígitos (entre 12 y 19).")]
        // El algoritmo de Luhn y la marca se validan en el servidor (ReglasTarjeta) y en jQuery en la vista.
        public string? numeroTarjeta { get; set; }

        [Display(Name = "Nombre del titular")]
        [Required(ErrorMessage = "Ingrese el nombre del titular.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "El nombre del titular debe tener entre 2 y 100 caracteres.")]
        [RegularExpression(@"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ ]+$", ErrorMessage = "El nombre del titular solo admite letras y espacios.")]
        public string? nombreTitularForm { get; set; }

        [Display(Name = "Vencimiento")]
        [Required(ErrorMessage = "Ingrese la fecha de vencimiento.")]
        [RegularExpression(@"^(0[1-9]|1[0-2])\/\d{2}$", ErrorMessage = "Use el formato MM/AA.")]
        public string? vencimiento { get; set; }

        [Display(Name = "Código de seguridad")]
        [Required(ErrorMessage = "Ingrese el código de seguridad.")]
        [RegularExpression(@"^\d{3,4}$", ErrorMessage = "El código de seguridad debe tener 3 o 4 dígitos.")]
        public string? cvv { get; set; }
    }

    // Reglas de tarjeta (DP-06): Luhn, marca por prefijo/longitud y vencimiento. Solo formato; no consulta a ningun banco.
    public static class ReglasTarjeta
    {
        public static bool LuhnValido(string numero)
        {
            if (string.IsNullOrEmpty(numero) || numero.Any(c => c < '0' || c > '9'))
            {
                return false;
            }
            int suma = 0;
            bool doblar = false;
            for (int i = numero.Length - 1; i >= 0; i--)
            {
                int d = numero[i] - '0';
                if (doblar)
                {
                    d *= 2;
                    if (d > 9) d -= 9;
                }
                suma += d;
                doblar = !doblar;
            }
            return suma % 10 == 0;
        }

        // prefijosReferencia: "34, 37" | "300-305" | "51-55, 2221-2720" | "4"
        public static bool CoincidePrefijo(string numero, string? prefijos)
        {
            if (string.IsNullOrWhiteSpace(prefijos))
            {
                return false;
            }
            foreach (var token in prefijos.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var partes = token.Split('-', StringSplitOptions.TrimEntries);
                if (partes.Length == 2 && int.TryParse(partes[0], out var desde) && int.TryParse(partes[1], out var hasta))
                {
                    int largo = partes[0].Length;
                    if (numero.Length >= largo && int.TryParse(numero.AsSpan(0, largo), out var valor) && valor >= desde && valor <= hasta)
                    {
                        return true;
                    }
                }
                else if (numero.StartsWith(token, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        public static Catalogo? DetectarMarca(string numero, IEnumerable<Catalogo> marcas)
        {
            return marcas.FirstOrDefault(m => CoincidePrefijo(numero, m.prefijosReferencia));
        }

        // La tarjeta vale hasta el ultimo dia del mes indicado
        public static bool VencimientoVigente(string mmaa, DateTime ahoraUtc)
        {
            if (mmaa.Length != 5 || !int.TryParse(mmaa.AsSpan(0, 2), out var mes) || !int.TryParse(mmaa.AsSpan(3, 2), out var anio))
            {
                return false;
            }
            if (mes < 1 || mes > 12)
            {
                return false;
            }
            var primerDiaSiguiente = new DateTime(2000 + anio, mes, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
            return primerDiaSiguiente > ahoraUtc;
        }
    }
}
