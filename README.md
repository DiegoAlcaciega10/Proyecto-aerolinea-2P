# Aerolínea VIP · Primera Entrega · Segundo Parcial · Grupo 06

Sistema web monolítico (ASP.NET Core 9 MVC, **asíncrono**) para la compra, reserva y administración de pasajes de una aerolínea VIP.

- **SQL Server**: solo identidad (ASP.NET Core Identity) — base `AerolineaVIP_Identity_2P`.
- **MongoDB**: todas las entidades operacionales — base `AerolineaVIP_MongoBD` (driver oficial `MongoDB.Driver`, todo con `async/await`).
- Vistas Razor, Bootstrap 5, jQuery (validación cliente) + validación en servidor (Data Annotations en clases `*_PARTIAL.cs`).

## Estructura

```
aerolinea_2p/
  MoldeMVC_Core.slnx
  database/
    Core_AerolineaVipIdentity.sql     SQL Server: base, tablas de Identity y datos iniciales
    Init_MongoDB_AerolineaVIP.js      MongoDB: 11 colecciones con $jsonSchema, índices, datos y vuelos futuros
  docs/Documentacion_PrimeraEntrega_2P.pdf   Documento de entrega (portada y evaluación DP-01..DP-15)
  MoldeMVC_Core/
    Program.cs                       SQL (Identity) + MongoDB + login federado + filtro + sesión
    Data/AerolineaMongoContext.cs    Colecciones MongoDB (equivalente a un DbContext)
    Data/ApplicationDbContext.cs     Solo Identity
    Models/Entidad.cs                Forma del documento (atributos Bson)
    Models/Entidad_PARTIAL.cs        Metadata (Data Annotations), campos de formulario y cálculos
    Roles/RolesUsuarios.cs           Roles y usuarios iniciales creados por código
    Filters/RedirectTo.cs            Filtro global (páginas privadas → login)
    Services/ServicioReservas.cs     Reglas de negocio de reservas (expiración, cancelación, concurrencia)
    Controllers/, Views/             Módulos MOD-01..MOD-13
    Areas/Identity/                  Login (usuario o correo), registro con rol, login externo
```

## Cómo ejecutar

1. **MongoDB** (servicio local en `mongodb://localhost:27017`):
   ```
   mongosh --file database/Init_MongoDB_AerolineaVIP.js
   ```
   (o pegar el contenido en la pestaña mongosh de Compass). Borra y recrea `AerolineaVIP_MongoBD`.
2. **SQL Server** (instancia local `.`): no hace falta ejecutar nada; al iniciar, la app aplica la migración
   `InicialIdentity` y crea roles y usuarios. Opcionalmente, `database/Core_AerolineaVipIdentity.sql` crea la
   base completa con los mismos datos. Si su instancia no es `.`, cambie `ConnectionStrings:DefaultConnection`
   en `appsettings.json`.
3. Abrir `MoldeMVC_Core.slnx` en Visual Studio 2022 y ejecutar (F5), o `dotnet run --project MoldeMVC_Core`.

## Usuarios creados por código (contraseñas académicas de prueba)

| Rol | Usuario | Contraseña |
|---|---|---|
| Superusuario | `superusuario` | `SuperUsuario123` |
| Administrador | `admin01` | `Admin123` |
| Counter | `counter01` | `Counter123` |
| Pasajero | `cliente01` … `cliente05` | `Cliente123` |

- El login acepta **nombre de usuario o correo**.
- El **registro público** siempre crea un **Pasajero** (validado en el servidor). Solo el Superusuario crea cuentas con otro rol.
- Gestión de roles (MOD-11): `Roles` (solo Superusuario) y `Usuarios` (Superusuario y Administrador, con restricciones).

## Login federado (MOD-13) — cuenta Microsoft

Sigue la guía *005 Login Federado*. Registrar la app en Microsoft Entra ID con la URI de redirección
`https://localhost:7084/signin-microsoft` (perfil https) y guardar las claves en user-secrets:

```
dotnet user-secrets set "MicrosoftClientId" "<Id. de aplicación (cliente)>" --project MoldeMVC_Core
dotnet user-secrets set "MicrosoftSecretId" "<VALOR del secreto de cliente>" --project MoldeMVC_Core
```

Sin claves, la app funciona y el botón externo simplemente no aparece.

## Pagos simulados (DP-06)

No hay cobros reales. Tarjeta que **termina en 0000** → pago **rechazado**; cualquier otra válida (Luhn) → **aprobado**.
Ejemplos: `4111 1111 1111 1111` (aprobado), `4111 1111 1117 0000` (rechazado). Solo se guardan los últimos 4 dígitos.

## Correspondencia con los 16 entregables

| # | Entregable | Dónde |
|---|---|---|
| 1 | Home con diseño propio | `HomeController`, `Views/Home/Index.cshtml` |
| 2–6 | Superusuario, administrador, roles, usuarios iniciales y asignación por código | `Roles/RolesUsuarios.cs` (llamado en `Program.cs`) |
| 7 | CRUD con scaffolding (adaptado a Mongo) | Vuelos, Itinerarios, Rutas, Frecuencias, Aeropuertos, Aeronaves, Pasajeros, Catálogos, Datos del emisor |
| 8 | Login con usuario y contraseña | `Areas/Identity/Pages/Account/Login` |
| 9 | Registro con usuario, correo, contraseña y rol | `Areas/Identity/Pages/Account/Register` |
| 10 | 21 interfaces | ver tabla siguiente |
| 11 | Mapa de navegación (11.4.2) | `Views/Shared/_Layout.cshtml` (público / pasajero / counter / administración) |
| 12 | Dos bases de datos + scripts | `database/` |
| 13 | Login federado | `Program.cs` (`AddMicrosoftAccount`), `ExternalLogin` |
| 14 | Dashboard con accesos | `AdminController.Index` (pantalla 17) |
| 15 | Gestión de roles | `RolesController`, `UsuariosController` |
| 16 | async/await en todo (RT-09) | todos los controladores y servicios |

| Pantalla | Ruta |
|---|---|
| 1 Inicio | `/` |
| 2 Inicio de sesión | `/Identity/Account/Login` |
| 3 Registro | `/Identity/Account/Register` |
| 4 Recuperación de acceso | `/Identity/Account/ForgotPassword` |
| 5 Búsqueda de vuelos | `/Vuelos/Buscar` |
| 6 Resultados y horarios | `/Vuelos/Resultados` |
| 7 Disponibilidad | `/Vuelos/Disponibilidad/{id}` |
| 8 Selección de vuelo y asiento | `/Reservas/SeleccionAsiento`, `/Reservas/SeleccionItinerario` |
| 9 Datos del pasajero | `/Reservas/Pasajeros` |
| 10 Reserva | `/Reservas/Confirmar` |
| 11 Compra y pago | `/Compras/Pagar` |
| 12 Confirmación de compra | `/Compras/Confirmacion` |
| 13 Consulta de reservas | `/Reservas/MisReservas` |
| 14 Gestión y cancelación | `/Reservas/Gestionar/{id}` |
| 15 Check-in | `/CheckIn` |
| 16 Comprobantes | `/Comprobantes` |
| 17 Panel del administrador | `/Admin` |
| 18 Vuelos e itinerarios | `/Vuelos`, `/Itinerarios` |
| 19 Aeronaves | `/Aeronaves` |
| 20 Usuarios, pasajeros y reservas | `/Usuarios`, `/Pasajeros`, `/Reservas` |
| 21 Reportes | `/Admin/Reportes` (exporta CSV) |

## Control de concurrencia (11.3.8)

Índices únicos parciales en `asignaciones`: `{vueloId, numeroAsiento}` y `{vueloId, pasajeroId}` para estados
PENDIENTE/CONFIRMADA. La reserva revalida la disponibilidad al guardar; si MongoDB rechaza por clave duplicada,
se compensa (se borra lo insertado) y se informa "El asiento ya no está disponible".
