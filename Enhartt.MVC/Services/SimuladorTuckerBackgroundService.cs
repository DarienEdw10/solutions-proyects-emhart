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

        // Control de activación del simulador desde la interfaz web
        public static bool SimulacionActiva { get; set; } = false;

        // Catálogo de celdas activas en planta
        private static readonly (int Id, string Codigo, string Area)[] Celdas =
        {
            (1, "CELDA-01", "WHEEL HOUSE"),
            (2, "CELDA-02", "DECKLID"),
            (3, "CELDA-03", "DECKLID"),
            (4, "CELDA-04", "FORD"),
            (5, "CELDA-05", "FORD")
        };

        // Perfiles nominales por Salida (1 a 5) alineados con el historial entrenado
        private static readonly Dictionary<int, (int Corriente, int VolArc, int Energia, int Tiempo, int Elevacion, int Caida, int Penetracion, int LonPer)> PerfilesSalida = new()
        {
            [1] = (1150, 22,  980, 35, 1, 22, -1, 28),
            [2] = ( 912, 22,  645, 26, 1, 22, -1, 28),
            [3] = (1300, 22, 1410, 43, 1, 22, -1, 61),
            [4] = (1086, 22,  900, 33, 1, 22, -1, 28),
            [5] = (1185, 22, 1060, 37, 2, 22, -1, 61)
        };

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
            int contadorSol = 99910;
            int indiceRotacion = 0;

            while (!stoppingToken.IsCancellationRequested)
            {
                if (SimulacionActiva)
                {
                    try
                    {
                        using var scope = _serviceProvider.CreateScope();
                        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                        contadorSol++;
                        indiceRotacion++;

                        // Rotar entre las 25 combinaciones (5 celdas x 5 salidas)
                        var celda = Celdas[(indiceRotacion - 1) % Celdas.Length];
                        int salida = ((indiceRotacion - 1) / Celdas.Length % 5) + 1;

                        // Cada 10 ciclos forzamos CELDA-01 Salida 3 para demostrar detección de falla silenciosa IA
                        bool inyectarAnomaliaSilenciosa = (indiceRotacion % 10 == 0);
                        if (inyectarAnomaliaSilenciosa)
                        {
                            celda = Celdas[0]; // CELDA-01 (WHEEL HOUSE)
                            salida = 3;
                        }

                        var basePerfil = PerfilesSalida[salida];

                        int corriente = basePerfil.Corriente + random.Next(-8, 9);
                        int volArc = basePerfil.VolArc + random.Next(-1, 2);
                        int tiempo = basePerfil.Tiempo + random.Next(-1, 2);
                        int energia = basePerfil.Energia + random.Next(-18, 19);
                        int elevacion = basePerfil.Elevacion;
                        int caida = basePerfil.Caida;
                        int penetracion = basePerfil.Penetracion;
                        int volPri = 25;

                        string estatus = "OK";
                        string? detalle = null;

                        if (inyectarAnomaliaSilenciosa)
                        {
                            // Parámetros eléctricos individuales siguen en rango (OK para Tucker),
                            // pero la relación multivariable se rompe (caída de energía y perno alto)
                            energia = (int)(basePerfil.Energia * 0.62);
                            elevacion = basePerfil.Elevacion + 3;
                            penetracion = basePerfil.Penetracion + 3;
                            estatus = "OK";
                            detalle = null;
                        }
                        else if (indiceRotacion % 23 == 0)
                        {
                            // Disparo NOK ocasional (~4%) para alimentar el KPI de calidad en turnos y Excel
                            volArc = basePerfil.VolArc + 7;
                            tiempo = basePerfil.Tiempo + 8;
                            estatus = "NOK";
                            detalle = $"VolArc: {volArc} [Max:26] | Tiempo: {tiempo} [Max:45]";
                        }

                        DateTime ahora = DateTime.Now;
                        int turnoActual = ObtenerTurnoActual(ahora);

                        var nuevoDisparo = new Parametro
                        {
                            IdentificadorId = celda.Id,
                            Linea = $"Out {salida}",
                            Salida = salida,
                            Programa = salida,
                            NumSol = contadorSol,
                            Corriente = corriente,
                            Energia = energia,
                            Tiempo = tiempo,
                            Penetracion = penetracion,
                            VolArc = volArc,
                            VolPri = volPri,
                            Elevacion = elevacion,
                            Caida = caida,
                            LonPer = basePerfil.LonPer,
                            EstatusCalidad = estatus,
                            DetallesFallas = detalle,
                            Fecha = ahora,
                            FechaCreacion = ahora
                        };

                        context.Parametros.Add(nuevoDisparo);
                        await context.SaveChangesAsync(stoppingToken);

                        // Emisión en tiempo real vía SignalR hacia el monitor en vivo
                        await _hubContext.Clients.All.SendAsync("RecibirNuevoDisparo", new
                        {
                            idRegistro = nuevoDisparo.IdRegistro,
                            celda = celda.Area,
                            codigoCelda = celda.Codigo,
                            idMaquina = celda.Id.ToString(),
                            salida = salida,
                            turno = turnoActual,
                            numSol = nuevoDisparo.NumSol,
                            corriente = nuevoDisparo.Corriente,
                            energia = nuevoDisparo.Energia,
                            tiempo = nuevoDisparo.Tiempo,
                            penetracion = nuevoDisparo.Penetracion,
                            volArc = nuevoDisparo.VolArc,
                            elevacion = nuevoDisparo.Elevacion,
                            caida = nuevoDisparo.Caida,
                            estatus = nuevoDisparo.EstatusCalidad,
                            detalle = nuevoDisparo.DetallesFallas ?? "-",
                            fecha = ahora.ToString("yyyy-MM-dd HH:mm:ss")
                        }, cancellationToken: stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error en generación o emisión de disparo simulado.");
                    }
                }

                // Ciclo de soldadura simulado cada 3 segundos para la demo en vivo
                await Task.Delay(3000, stoppingToken);
            }
        }

        private static int ObtenerTurnoActual(DateTime fecha)
        {
            int hora = fecha.Hour;
            if (hora >= 6 && hora < 14) return 1;
            if (hora >= 14 && hora < 22) return 2;
            return 3;
        }
    }
}