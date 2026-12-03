#nullable disable
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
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
    public class ExternalLoginModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<ExternalLoginModel> _logger;

        public ExternalLoginModel(
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            ILogger<ExternalLoginModel> logger)
        {
            _signInManager = signInManager;
            _userManager = userManager;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ProviderDisplayName { get; set; }

        public string ReturnUrl { get; set; }

        [TempData]
        public string ErrorMessage { get; set; }

        public class InputModel
        {
            [Required(ErrorMessage = "Ingrese el nombre de usuario.")]
            [StringLength(50, MinimumLength = 3, ErrorMessage = "El usuario debe tener entre 3 y 50 caracteres.")]
            [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "El usuario solo puede contener letras, números, punto, guion y guion bajo.")]
            [Display(Name = "Usuario")]
            public string UserName { get; set; }

            [Required(ErrorMessage = "Ingrese el correo electrónico.")]
            [EmailAddress(ErrorMessage = "El correo electrónico no es válido.")]
            [Display(Name = "Correo")]
            public string Email { get; set; }
        }

        public IActionResult OnGet() => RedirectToPage("./Login");

        public IActionResult OnPost(string provider, string returnUrl = null)
        {
            // Solicita la redirección al proveedor externo de inicio de sesión
            var redirectUrl = Url.Page("./ExternalLogin", pageHandler: "Callback", values: new { returnUrl });
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
            return new ChallengeResult(provider, properties);
        }

        public async Task<IActionResult> OnGetCallbackAsync(string returnUrl = null, string remoteError = null)
        {
            returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
            if (remoteError != null)
            {
                _logger.LogWarning("Error del proveedor externo: {Error}", remoteError);
                ErrorMessage = "No se pudo completar el ingreso con el proveedor externo. Intente nuevamente.";
                return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
            }
            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info == null)
            {
                ErrorMessage = "No se pudo cargar la información del proveedor externo.";
                return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
            }

            // Si el usuario ya tiene una cuenta vinculada con este proveedor, inicia sesión
            var result = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);
            if (result.Succeeded)
            {
                var existente = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
                if (existente != null)
                {
                    SesionUsuario.Guardar(HttpContext.Session, existente);
                }
                _logger.LogInformation("Ingreso con el proveedor {LoginProvider}.", info.LoginProvider);
                return LocalRedirect(returnUrl);
            }
            if (result.IsLockedOut)
            {
                return RedirectToPage("./Lockout");
            }

            // Si no tiene cuenta, se le pide usuario y correo para crearla
            ReturnUrl = returnUrl;
            ProviderDisplayName = info.ProviderDisplayName;
            var correo = info.Principal.FindFirstValue(ClaimTypes.Email);
            Input = new InputModel
            {
                Email = correo,
                UserName = string.IsNullOrWhiteSpace(correo) ? null : correo.Split('@')[0]
            };
            return Page();
        }

        public async Task<IActionResult> OnPostConfirmationAsync(string returnUrl = null)
        {
            returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info == null)
            {
                ErrorMessage = "No se pudo cargar la información del proveedor externo.";
                return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
            }

            if (ModelState.IsValid)
            {
                var correoProveedor = info.Principal.FindFirstValue(ClaimTypes.Email);
                var user = new ApplicationUser
                {
                    UserName = Input.UserName.Trim(),
                    Email = Input.Email.Trim(),
                    Nombres = info.Principal.FindFirstValue(ClaimTypes.GivenName),
                    Apellidos = info.Principal.FindFirstValue(ClaimTypes.Surname),
                    // Solo se considera confirmado si el correo coincide con el que entregó el proveedor
                    EmailConfirmed = string.Equals(correoProveedor, Input.Email.Trim(), StringComparison.OrdinalIgnoreCase)
                };

                var result = await _userManager.CreateAsync(user);
                if (result.Succeeded)
                {
                    // SEGURIDAD: una cuenta creada desde un proveedor externo siempre es Pasajero
                    result = await _userManager.AddToRoleAsync(user, RolesUsuarios.Pasajero);
                    if (result.Succeeded)
                    {
                        result = await _userManager.AddLoginAsync(user, info);
                        if (result.Succeeded)
                        {
                            _logger.LogInformation("Cuenta creada con el proveedor {Name}.", info.LoginProvider);
                            await _signInManager.SignInAsync(user, isPersistent: false, info.LoginProvider);
                            SesionUsuario.Guardar(HttpContext.Session, user);
                            return LocalRedirect(returnUrl);
                        }
                    }
                    // Si algo falló después de crear la cuenta, se elimina para no dejarla a medias
                    await _userManager.DeleteAsync(user);
                }

                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Code switch
                    {
                        "DuplicateUserName" => "Ese nombre de usuario ya está en uso.",
                        "DuplicateEmail" => "Ese correo electrónico ya está registrado.",
                        _ => "No se pudo crear la cuenta. Revise los datos ingresados."
                    });
                }
            }

            ProviderDisplayName = info.ProviderDisplayName;
            ReturnUrl = returnUrl;
            return Page();
        }
    }
}
