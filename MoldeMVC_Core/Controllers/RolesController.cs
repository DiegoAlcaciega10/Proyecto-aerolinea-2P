using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Controllers
{
    // MOD-11: gestión de roles. Acceso exclusivo del Superusuario.
    [Authorize(Roles = "Superusuario")]
    public class RolesController : Controller
    {
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<RolesController> _logger;

        private static readonly HashSet<string> _rolesProtegidos = new(RolesUsuarios.TodosLosRoles, StringComparer.OrdinalIgnoreCase);

        public RolesController(RoleManager<IdentityRole> roleManager, UserManager<ApplicationUser> userManager, ILogger<RolesController> logger)
        {
            _roleManager = roleManager;
            _userManager = userManager;
            _logger = logger;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                var roles = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
                var conteos = new Dictionary<string, int>();
                foreach (var rol in roles)
                {
                    conteos[rol.Id] = (await _userManager.GetUsersInRoleAsync(rol.Name!)).Count;
                }
                ViewBag.Conteos = conteos;
                return View(roles);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la lista de roles.");
                TempData["Error"] = "No se pudo cargar la lista de roles. Intente nuevamente.";
                ViewBag.Conteos = new Dictionary<string, int>();
                return View(new List<IdentityRole>());
            }
        }

        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string roleName)
        {
            if (string.IsNullOrWhiteSpace(roleName))
            {
                ModelState.AddModelError("", "El nombre del rol es obligatorio.");
                return View();
            }

            var nombre = roleName.Trim();
            var errorNombre = ValidarNombre(nombre);
            if (errorNombre != null)
            {
                ModelState.AddModelError("", errorNombre);
                return View();
            }

            try
            {
                if (await _roleManager.RoleExistsAsync(nombre))
                {
                    ModelState.AddModelError("", $"El rol '{nombre}' ya existe.");
                    return View();
                }

                var resultado = await _roleManager.CreateAsync(new IdentityRole(nombre));
                if (resultado.Succeeded)
                {
                    TempData["Mensaje"] = $"Rol '{nombre}' creado correctamente.";
                    return RedirectToAction(nameof(Index));
                }

                foreach (var error in resultado.Errors)
                {
                    ModelState.AddModelError("", "No se pudo crear el rol. Verifique el nombre ingresado.");
                    _logger.LogWarning("Error al crear rol {Rol}: {Codigo}", nombre, error.Code);
                    break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear el rol {RoleName}.", nombre);
                ModelState.AddModelError("", "Ocurrió un error inesperado al crear el rol.");
            }

            return View();
        }

        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id)) return NotFound();

            var role = await _roleManager.FindByIdAsync(id);
            if (role == null) return NotFound();

            if (EsProtegido(role.Name))
            {
                TempData["Error"] = $"El rol '{role.Name}' es un rol del sistema y no se puede renombrar.";
                return RedirectToAction(nameof(Index));
            }

            return View(role);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, string roleName)
        {
            if (string.IsNullOrEmpty(id)) return NotFound();

            var role = await _roleManager.FindByIdAsync(id);
            if (role == null) return NotFound();

            if (EsProtegido(role.Name))
            {
                TempData["Error"] = $"El rol '{role.Name}' es un rol del sistema y no se puede renombrar.";
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(roleName))
            {
                ModelState.AddModelError("", "El nombre del rol no puede quedar vacío.");
                return View(role);
            }

            var nuevoNombre = roleName.Trim();
            var errorNombre = ValidarNombre(nuevoNombre);
            if (errorNombre != null)
            {
                ModelState.AddModelError("", errorNombre);
                return View(role);
            }

            try
            {
                // Nombre único (otro rol con el mismo nombre)
                var otro = await _roleManager.FindByNameAsync(nuevoNombre);
                if (otro != null && otro.Id != role.Id)
                {
                    ModelState.AddModelError("", $"Ya existe un rol llamado '{nuevoNombre}'.");
                    return View(role);
                }

                role.Name = nuevoNombre;
                var resultado = await _roleManager.UpdateAsync(role);
                if (resultado.Succeeded)
                {
                    TempData["Mensaje"] = $"Rol actualizado a '{nuevoNombre}'.";
                    return RedirectToAction(nameof(Index));
                }

                _logger.LogWarning("Error al actualizar el rol {RoleId}: {Errores}", id, string.Join(",", resultado.Errors.Select(e => e.Code)));
                ModelState.AddModelError("", "No se pudo actualizar el rol. Verifique el nombre ingresado.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar el rol {RoleId}.", id);
                ModelState.AddModelError("", "Ocurrió un error inesperado al actualizar el rol.");
            }

            // Se recarga el nombre original para el formulario
            var original = await _roleManager.FindByIdAsync(id);
            return View(original ?? role);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                TempData["Error"] = "Identificador de rol inválido.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                var role = await _roleManager.FindByIdAsync(id);
                if (role == null)
                {
                    TempData["Error"] = "El rol que intenta eliminar no existe.";
                    return RedirectToAction(nameof(Index));
                }

                if (EsProtegido(role.Name))
                {
                    TempData["Error"] = $"El rol '{role.Name}' es un rol del sistema y no se puede eliminar.";
                    return RedirectToAction(nameof(Index));
                }

                // MOD-11: un rol con usuarios asignados no se elimina
                var usuarios = await _userManager.GetUsersInRoleAsync(role.Name!);
                if (usuarios.Count > 0)
                {
                    TempData["Error"] = $"No se puede eliminar el rol '{role.Name}' porque tiene {usuarios.Count} usuario(s) asignado(s).";
                    return RedirectToAction(nameof(Index));
                }

                var resultado = await _roleManager.DeleteAsync(role);
                if (resultado.Succeeded)
                {
                    TempData["Mensaje"] = $"Rol '{role.Name}' eliminado.";
                }
                else
                {
                    TempData["Error"] = "No se pudo eliminar el rol.";
                }
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Error de integridad al eliminar el rol {RoleId}.", id);
                TempData["Error"] = "No se puede eliminar el rol porque tiene datos asociados.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado al eliminar el rol {RoleId}.", id);
                TempData["Error"] = "Ocurrió un error inesperado al eliminar el rol.";
            }

            return RedirectToAction(nameof(Index));
        }

        private static bool EsProtegido(string? nombre) => !string.IsNullOrEmpty(nombre) && _rolesProtegidos.Contains(nombre);

        // Validacion de servidor: 2..50 caracteres, solo letras, numeros y espacios
        private static string? ValidarNombre(string nombre)
        {
            if (nombre.Length < 2 || nombre.Length > 50)
                return "El nombre del rol debe tener entre 2 y 50 caracteres.";
            if (!System.Text.RegularExpressions.Regex.IsMatch(nombre, @"^[\p{L}\p{N} ]+$"))
                return "El nombre del rol solo puede contener letras, números y espacios.";
            return null;
        }
    }
}
