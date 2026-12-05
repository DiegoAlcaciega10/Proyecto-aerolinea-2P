using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Filters;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

var builder = WebApplication.CreateBuilder(args);

//******************** Cultura: espanol de Ecuador con punto decimal ****************
// Los inputs numericos del navegador envian "450.00"; con la coma de es-EC el model
// binding de decimal fallaria. Se usa es-EC con punto como separador decimal.
var cultura = new System.Globalization.CultureInfo("es-EC");
cultura.NumberFormat.NumberDecimalSeparator = ".";
cultura.NumberFormat.NumberGroupSeparator = ",";
cultura.NumberFormat.CurrencyDecimalSeparator = ".";
cultura.NumberFormat.CurrencyGroupSeparator = ",";
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = cultura;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = cultura;

// Razor escribe tildes, ñ y flechas (→) tal cual en el HTML, sin convertirlas en &#x...;
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));

//******************** SQL Server: SOLO Identity *********************************
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

//******************** MongoDB: entidades operacionales *************************
builder.Services.Configure<MongoDbSettings>(
    builder.Configuration.GetSection("MongoDbSettings"));

builder.Services.AddSingleton<IMongoClient>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
    return new MongoClient(settings.ConnectionString);
});

builder.Services.AddSingleton(sp =>
{
    var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
    var client = sp.GetRequiredService<IMongoClient>();
    return client.GetDatabase(settings.DatabaseName);
});

builder.Services.AddSingleton<AerolineaMongoContext>();

//******************** MVC + filtro global (Guia de Filtros) *********************
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<RedirectTo>();
});
builder.Services.AddRazorPages();

//******************** Sesiones *************************************************
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

//******************** Login federado (MOD-13): cuenta Microsoft *****************
// Las claves se leen de user-secrets o appsettings: MicrosoftClientId y MicrosoftSecretId.
// Si no estan configuradas, el boton externo simplemente no aparece.
var microsoftClientId = builder.Configuration["MicrosoftClientId"];
var microsoftSecretId = builder.Configuration["MicrosoftSecretId"];
if (!string.IsNullOrWhiteSpace(microsoftClientId) && !string.IsNullOrWhiteSpace(microsoftSecretId))
{
    builder.Services.AddAuthentication()
        .AddMicrosoftAccount(opciones =>
        {
            opciones.ClientId = microsoftClientId;
            opciones.ClientSecret = microsoftSecretId;
        });
}

//******************** Configurar la autenticación *******************************
builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    // Requisitos de la contraseña (politica academica del proyecto)
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;

    // No requerimos la confirmación de cuenta para iniciar sesión
    options.SignIn.RequireConfirmedAccount = false;
    options.User.RequireUniqueEmail = true;
})
.AddRoles<IdentityRole>() // soporte para roles
.AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, opciones =>
{
    opciones.LoginPath = "/Identity/Account/Login";
    opciones.AccessDeniedPath = "/Identity/Account/AccessDenied";
    opciones.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    opciones.SlidingExpiration = true;
});
builder.Services.AddTransient<IEmailSender, SmtpEmailSender>();


var app = builder.Build();

//******************** Migraciones, roles y usuarios iniciales por código ********
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<ApplicationDbContext>();
    await context.Database.MigrateAsync();
    await RolesUsuarios.InitializeRoles(services);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Error", "?codigo={0}");
app.UseHttpsRedirection();
app.UseRequestLocalization(new Microsoft.AspNetCore.Builder.RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(cultura),
    SupportedCultures = new[] { cultura },
    SupportedUICultures = new[] { cultura }
});
app.UseSession();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();

public partial class Program { }
