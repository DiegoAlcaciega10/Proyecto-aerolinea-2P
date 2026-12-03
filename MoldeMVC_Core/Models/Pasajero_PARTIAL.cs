using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Pasajero
    // [ModelMetadataType] une esta clase con PasajeroMetadata: ASP.NET lee las
    // validaciones de alli como si estuvieran escritas en la entidad.
    [ModelMetadataType(typeof(PasajeroMetadata))]
    public partial class Pasajero : IValidatableObject
    {
        // ---------- CAMPOS DEL FORMULARIO (no se guardan en MongoDB) ----------
        // Codigo del tipo de documento elegido (CEDULA / PASAPORTE). Con el, el
        // controlador arma el subdocumento tipoDocumento leyendo el catalogo.
        [BsonIgnore]
        public string? tipoDocumentoCodigo { get; set; }

        // ---------- LOGICA DE NEGOCIO (calculos) ----------
        [BsonIgnore, ValidateNever]
        public string NombreCompleto => nombres + " " + apellidos;

        [BsonIgnore, ValidateNever]
        public string DocumentoTexto => (tipoDocumento?.descripcion ?? tipoDocumentoCodigo ?? "") + " " + numeroDocumento;

        // Validacion del digito verificador de la cedula ecuatoriana (modulo 10)
        public static bool ValidarCedula(string? cedula)
        {
            if (string.IsNullOrEmpty(cedula) || cedula.Length != 10 || !cedula.All(char.IsDigit))
            {
                return false;
            }

            int provincia = int.Parse(cedula.Substring(0, 2));
            if (provincia < 1 || (provincia > 24 && provincia != 30))
            {
                return false;
            }

            int suma = 0;
            for (int i = 0; i < 9; i++)
            {
                int digito = cedula[i] - '0';
                if (i % 2 == 0)
                {
                    int doble = digito * 2;
                    suma += doble > 9 ? doble - 9 : doble;
                }
                else
                {
                    suma += digito;
                }
            }

            int verificador = cedula[9] - '0';
            int modulo = suma % 10;
            return (modulo == 0 && verificador == 0) || (10 - modulo == verificador);
        }

        // Validaciones que dependen de mas de un campo (se ejecutan en el servidor)
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var codigo = tipoDocumentoCodigo ?? tipoDocumento?.codigo;
            if (codigo == "CEDULA" && !ValidarCedula(numeroDocumento))
            {
                yield return new ValidationResult("La cédula ingresada no es válida.", new[] { nameof(numeroDocumento) });
            }

            if (fechaNacimiento.HasValue && fechaNacimiento.Value.Date > DateTime.Today)
            {
                yield return new ValidationResult("La fecha de nacimiento no puede ser futura.", new[] { nameof(fechaNacimiento) });
            }
        }
    }

    // ---------- METADATA: validaciones y nombres para mostrar ----------
    public class PasajeroMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [ValidateNever]
        public TipoDocumentoPasajero tipoDocumento { get; set; } = default!;

        [Display(Name = "Tipo de documento")]
        [Required(ErrorMessage = "Seleccione el tipo de documento.")]
        public string? tipoDocumentoCodigo { get; set; }

        [Display(Name = "Número de documento")]
        [Required(ErrorMessage = "Ingrese el número de documento.")]
        [StringLength(20, MinimumLength = 5, ErrorMessage = "El documento debe tener entre 5 y 20 caracteres.")]
        [RegularExpression(@"^[a-zA-Z0-9]+$", ErrorMessage = "El documento solo puede contener letras y números.")]
        public string numeroDocumento { get; set; } = default!;

        [Display(Name = "Nombres")]
        [Required(ErrorMessage = "Ingrese los nombres.")]
        [StringLength(100, ErrorMessage = "Máximo 100 caracteres.")]
        [RegularExpression(@"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ ]+$", ErrorMessage = "Solo letras y espacios.")]
        public string nombres { get; set; } = default!;

        [Display(Name = "Apellidos")]
        [Required(ErrorMessage = "Ingrese los apellidos.")]
        [StringLength(100, ErrorMessage = "Máximo 100 caracteres.")]
        [RegularExpression(@"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ ]+$", ErrorMessage = "Solo letras y espacios.")]
        public string apellidos { get; set; } = default!;

        [Display(Name = "Fecha de nacimiento")]
        [DataType(DataType.Date)]
        public DateTime? fechaNacimiento { get; set; }

        [Display(Name = "Correo")]
        [EmailAddress(ErrorMessage = "Ingrese un correo válido.")]
        [StringLength(256)]
        public string? correo { get; set; }

        [Display(Name = "Teléfono")]
        [StringLength(20, ErrorMessage = "Máximo 20 caracteres.")]
        [RegularExpression(@"^[0-9+ ]+$", ErrorMessage = "Solo dígitos, espacios y el signo +.")]
        public string? telefono { get; set; }

        [Display(Name = "Fecha de registro")]
        [ValidateNever]
        public DateTime fechaRegistro { get; set; }
    }
}
