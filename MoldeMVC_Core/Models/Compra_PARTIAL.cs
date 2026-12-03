using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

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
