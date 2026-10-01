using Enhartt.Domain.Data;
using Enhartt.Domain.Repositories;
using Enhartt.MVC.Services;
using Magna.Cosma.Autotek.Autentificacion.Library;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.EntityFrameworkCore;
using Logger = Magna.Cosma.Autotek.Log.Logger;
using Enhartt.Web.Hubs;
using Enhartt.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// =============================================================
// 1. CONFIGURACIÓN DEL LOGGER CORPORATIVO (Magna Autotek)
// =============================================================
Magna.Cosma.Autotek.Log.Settings logSettings = new();
builder.Configuration.GetSection("LogSettings").Bind(logSettings);

var directorioLogs = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
if (!Directory.Exists(directorioLogs))
{
    Directory.CreateDirectory(directorioLogs);
}

// Configuración del archivo físico de Logs
string nombreArchivoLog = string.IsNullOrWhiteSpace(logSettings.ArchivoDeLog)
    ? "TuckerMonitor-00.log"
    : logSettings.ArchivoDeLog;

logSettings.ArchivoDeLog = Path.Combine(directorioLogs, Path.GetFileName(nombreArchivoLog));
Logger logger = new(logSettings);

// Inyección del logger corporativo como Singleton
builder.Services.AddSingleton(logger);

// =============================================================
// 2. CONFIGURACIÓN DE AUTENTICACIÓN Y REPOSITORIO DE EMPLEADOS
// =============================================================
SettingsAutentificacion settingsAutentificacion = new();
builder.Configuration.GetSection("SettingsAutentificacion").Bind(settingsAutentificacion);

// Inyección como Singleton para mantener el caché y evitar reconexiones lentas en cada petición HTTP
builder.Services.AddSingleton<RepositorioEmpleados>(sp =>
    new RepositorioEmpleados(settingsAutentificacion, logger));

// =============================================================
// 3. INYECCIÓN DE DEPENDENCIAS MVC, BD Y SIGNALR
// =============================================================
builder.Services.AddControllersWithViews();

// Configuración de DbContext con control de reconexión y timeouts
builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"), sqlOptions =>
    {
        sqlOptions.CommandTimeout(15); // Aumentado a 15s para evitar abortos en cálculo T-SQL
        sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 2,
            maxRetryDelay: TimeSpan.FromSeconds(2),
            errorNumbersToAdd: null);
    });
});

builder.Services.AddScoped<IRepository, Repository>();
builder.Services.AddScoped<EnharttService>();
builder.Services.AddHttpContextAccessor();

// *** REGISTRO DE SIGNALR Y SERVICIO EN SEGUNDO PLANO (SIMULADOR) ***
builder.Services.AddSignalR();
builder.Services.AddHostedService<SimuladorTuckerBackgroundService>();

// Autenticación integrada de Windows
builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme)
    .AddNegotiate();

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = options.DefaultPolicy;
});

var app = builder.Build();

// =============================================================
// 4. PIPELINE HTTP
// =============================================================
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// =============================================================
// AUDITORÍA DE INICIO DE SESIÓN Y ACCESOS WEB
// =============================================================
app.Use(async (context, next) =>
{
    // Solo auditar accesos a páginas principales (ignorar estáticos, css, js, api polling y sockets)
    var path = context.Request.Path.Value?.ToLower() ?? "";
    bool esRutaVista = path == "" || path == "/" || path.StartsWith("/home") || path.StartsWith("/recetas") || path.StartsWith("/logs");
    bool esLlamadaApiOEstatal = path.Contains(".") || path.Contains("obtener") || path.Contains("revalidar") || path.StartsWith("/telemetriahub");

    if (esRutaVista && !esLlamadaApiOEstatal && context.User?.Identity?.IsAuthenticated == true)
    {
        string cwid = context.User.Identity.Name ?? "Desconocido";
        var log = context.RequestServices.GetService<Logger>();

        log?.Registrar(
            nivel: Logger.NivelesLog.Detallado,
            tipo: Logger.TiposLog.Informativo,
            origen: "Seguridad.Acceso",
            texto: $"El usuario [{cwid}] inició sesión / ingresó a la vista [{path}].");
    }

    await next();
});

// Endpoints
app.MapHub<TelemetriaHub>("/telemetriaHub");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

using (var scope = app.Services.CreateScope())
{
    var repoEmpleados = scope.ServiceProvider.GetRequiredService<RepositorioEmpleados>();
    _ = repoEmpleados.PrecargarPadronAsync();
}

app.Run();