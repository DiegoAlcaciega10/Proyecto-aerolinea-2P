#nullable disable
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<RegisterModel> _logger;

        public RegisterModel(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            RoleManager<IdentityRole> roleManager,
            ILogger<RegisterModel> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public string ReturnUrl { get; set; }

        public IList<AuthenticationScheme> ExternalLogins { get; set; } = new List<AuthenticationScheme>();

        // Roles que el visitante actual puede elegir: solo el Superusuario puede elegir cualquiera de los 4
        public IList<string> RolesPermitidos => User.IsInRole(RolesUsuarios.Superusuario)
            ? RolesUsuarios.TodosLosRoles.ToList()
            : new List<string> { RolesUsuarios.Pasajero };

        public class InputModel
        {
            [Required(ErrorMessage = "Ingrese el nombre de usuario.")]
            [StringLength(50, MinimumLength = 3, ErrorMessage = "El usuario debe tener entre 3 y 50 caracteres.")]
            [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "El usuario solo puede contener letras, números, punto, guion y guion bajo.")]
            [Display(Name = "Usuario")]
            public string UserName { get; set; }

            [Required(ErrorMessage = "Ingrese sus nombres.")]
            [StringLength(100, MinimumLength = 2, ErrorMessage = "Los nombres deben tener entre 2 y 100 caracteres.")]
            [RegularExpression(@"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ ]+$", ErrorMessage = "Los nombres solo pueden contener letras y espacios.")]
            [Display(Name = "Nombres")]
            public string Nombres { get; set; }

            [Required(ErrorMessage = "Ingrese sus apellidos.")]
            [StringLength(100, MinimumLength = 2, ErrorMessage = "Los apellidos deben tener entre 2 y 100 caracteres.")]
            [RegularExpression(@"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ ]+$", ErrorMessage = "Los apellidos solo pueden contener letras y espacios.")]
            [Display(Name = "Apellidos")]
            public string Apellidos { get; set; }

            [Required(ErrorMessage = "Ingrese el correo electrónico.")]
            [EmailAddress(ErrorMessage = "El correo electrónico no es válido.")]
            [Display(Name = "Correo")]
            public string Email { get; set; }

            [Required(ErrorMessage = "Ingrese la contraseña.")]
            [StringLength(100, MinimumLength = 6, ErrorMessage = "La contraseña debe tener al menos {2} caracteres.")]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            [DataType(DataType.Password)]
            [Display(Name = "Confirmar contraseña")]
            [Compare("Password", ErrorMessage = "La contraseña y su confirmación no coinciden.")]
            public string ConfirmPassword { get; set; }

            [Display(Name = "Rol")]
            public string Rol { get; set; }
        }

        public async Task OnGetAsync(string returnUrl = null)
        {
            Input.Rol = RolesUsuarios.Pasajero;
            ReturnUrl = returnUrl;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            var esSuperusuario = User.IsInRole(RolesUsuarios.Superusuario);

            // SEGURIDAD: el servidor decide el rol. Un visitante solo puede ser Pasajero, aunque postee otro valor.
            var rolSolicitado = string.IsNullOrWhiteSpace(Input.Rol) ? RolesUsuarios.Pasajero : Input.Rol.Trim();
            if (!RolesPermitidos.Contains(rolSolicitado))
            {
                ModelState.AddModelError("Input.Rol", "El rol seleccionado no está permitido.");
            }
            else if (!await _roleManager.RoleExistsAsync(rolSolicitado))
            {
                ModelState.AddModelError("Input.Rol", "El rol seleccionado no existe.");
            }

            if (ModelState.IsValid)
            {
                var user = new ApplicationUser
                {
                    UserName = Input.UserName.Trim(),
                    Email = Input.Email.Trim(),
                    Nombres = Input.Nombres.Trim(),
                    Apellidos = Input.Apellidos.Trim(),
                    EmailConfirmed = true
                };

                var result = await _userManager.CreateAsync(user, Input.Password);
                if (result.Succeeded)
                {
                    var rolResult = await _userManager.AddToRoleAsync(user, rolSolicitado);
                    if (!rolResult.Succeeded)
                    {
                        // Sin rol la cuenta quedaría a medias: se elimina y se informa
                        await _userManager.DeleteAsync(user);
                        ModelState.AddModelError(string.Empty, "No se pudo asignar el rol a la cuenta. Intente nuevamente.");
                        ReturnUrl = returnUrl;
                        return Page();
                    }

                    _logger.LogInformation("Se creó la cuenta {UserName} con rol {Rol}.", user.UserName, rolSolicitado);

                    if (esSuperusuario)
                    {
                        // No se cambia la sesión del Superusuario
                        TempData["Mensaje"] = $"Cuenta '{user.UserName}' creada con el rol {rolSolicitado}.";
                        return RedirectToAction("Index", "Usuarios", new { area = "" });
                    }

                    await _signInManager.SignInAsync(user, isPersistent: false);
                    SesionUsuario.Guardar(HttpContext.Session, user);
                    return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/"));
                }

                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, TraducirError(error));
                }
            }

            ReturnUrl = returnUrl;
            return Page();
        }

        private static string TraducirError(IdentityError error) => error.Code switch
        {
            "DuplicateUserName" => "Ese nombre de usuario ya está en uso.",
            "DuplicateEmail" => "Ese correo electrónico ya está registrado.",
            "InvalidUserName" => "El nombre de usuario contiene caracteres no permitidos.",
            "InvalidEmail" => "El correo electrónico no es válido.",
            "PasswordTooShort" => "La contraseña es demasiado corta.",
            _ => "No se pudo crear la cuenta. Revise los datos ingresados."
        };
    }
}
