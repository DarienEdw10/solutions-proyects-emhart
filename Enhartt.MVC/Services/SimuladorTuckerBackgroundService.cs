using Enhartt.Domain.Data;
using Enhartt.Domain.Models;
using Enhartt.Web.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Enhartt.Web.Services
{
    public class SimuladorTuckerBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly IHubContext<TelemetriaHub> _hubContext;
        private readonly ILogger<SimuladorTuckerBackgroundService> _logger;

        // Control de activación del simulador
        public static bool SimulacionActiva { get; set; } = false;

        public SimuladorTuckerBackgroundService(
            IServiceProvider serviceProvider,
            IHubContext<TelemetriaHub> hubContext,
            ILogger<SimuladorTuckerBackgroundService> logger)
        {
            _serviceProvider = serviceProvider;
            _hubContext = hubContext;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var random = new Random();
            int contadorSol = 99910; // Correlativo base para disparos simulados

            while (!stoppingToken.IsCancellationRequested)
            {
                if (SimulacionActiva)
                {
                    try
                    {
                        using var scope = _serviceProvider.CreateScope();
                        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                        // 1. Generación de variables enteras (esquema int de SQL Server)
                        contadorSol++;
                        int corriente = 1280 + random.Next(-20, 21); // Rango: 1260 A - 1300 A
                        int energia = 1240 + random.Next(-15, 16);   // Rango: 1225 J - 1255 J
                        int tiempo = 39 + random.Next(-2, 3);        // Rango: 37 ms - 41 ms
                        int penetracion = -1;                        // -1 mm
                        int volArc = 15 + random.Next(0, 3);         // Rango: 15 V - 17 V
                        int volPri = 220;                            // 220 V

                        // 2. Lógica de tolerancia de prueba respecto a receta
                        string estatus = (volArc < 16 || corriente < 1250) ? "NOK" : "OK";
                        string detalle = estatus == "NOK" 
                            ? $"VolArc: {volArc} [Min:16, Max:33]" 
                            : "-";

                        DateTime ahora = DateTime.Now;

                        // 3. Creación de la entidad con tipos int nativos
                        var nuevoDisparo = new Parametro
                        {
                            IdentificadorId = 1, // Celda 1 (WHEEL HOUSE)
                            Salida = 2,
                            NumSol = contadorSol,
                            Corriente = corriente,
                            Energia = energia,
                            Tiempo = tiempo,
                            Penetracion = penetracion,
                            VolArc = volArc,
                            VolPri = volPri,
                            Elevacion = 2,
                            LonPer = 15,
                            EstatusCalidad = estatus,
                            DetallesFallas = detalle,
                            Fecha = ahora,
                            FechaCreacion = ahora
                        };

                        context.Parametros.Add(nuevoDisparo);
                        await context.SaveChangesAsync(stoppingToken);

                        // 4. Notificación vía SignalR a todos los dashboards activos
                        await _hubContext.Clients.All.SendAsync("RecibirNuevoDisparo", new
                        {
                            idRegistro = nuevoDisparo.IdRegistro,
                            celda = "WHEEL HOUSE",
                            idMaquina = "1",
                            salida = 2,
                            turno = 1,
                            numSol = nuevoDisparo.NumSol,
                            corriente = nuevoDisparo.Corriente,
                            energia = nuevoDisparo.Energia,
                            tiempo = nuevoDisparo.Tiempo,
                            penetracion = nuevoDisparo.Penetracion,
                            volArc = nuevoDisparo.VolArc,
                            estatus = nuevoDisparo.EstatusCalidad,
                            detalle = nuevoDisparo.DetallesFallas,
                            fecha = ahora.ToString("yyyy-MM-dd HH:mm:ss")
                        }, cancellationToken: stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error en generación o emisión de disparo simulado.");
                    }
                }

                // Ciclo de soldadura simulado cada 4 segundos
                await Task.Delay(4000, stoppingToken);
            }
        }
    }
}