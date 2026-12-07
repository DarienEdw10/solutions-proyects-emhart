using System.Data;
using Enhartt.Domain.Data;
using Enhartt.MVC.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Enhartt.MVC.Controllers
{
    public class AnaliticaController : Controller
    {
        private readonly AppDbContext _context;

        public AnaliticaController(AppDbContext context)
        {
            _context = context;
        }

        // =========================================================================
        // 1. COMPARATIVA MULTI-CELDA Y AUDITORÍA SPC
        // =========================================================================
        [HttpGet]
        public async Task<IActionResult> Index([FromQuery] ComparativaFiltroViewModel filtros)
        {
            var maquinas = await _context.Maquinas
                .AsNoTracking()
                .Where(m => m.Activo)
                .ToDictionaryAsync(m => m.Id, m => m.Celda ?? m.IdMaquina);

            var query = _context.Parametros
                .AsNoTracking()
                .Where(p => p.Fecha.HasValue && p.Fecha.Value >= filtros.FechaInicio && p.Fecha.Value <= filtros.FechaFin);

            if (filtros.IdsMaquinas != null && filtros.IdsMaquinas.Any())
                query = query.Where(p => p.IdentificadorId.HasValue && filtros.IdsMaquinas.Contains(p.IdentificadorId.Value));

            if (filtros.Salida.HasValue)
                query = query.Where(p => p.Salida == filtros.Salida.Value);

            if (!string.IsNullOrWhiteSpace(filtros.Estatus) && filtros.Estatus != "TODOS")
                query = query.Where(p => p.EstatusCalidad == filtros.Estatus);

            var registros = await query
                .OrderByDescending(p => p.Fecha)
                .Take(5000)
                .ToListAsync();

            var recetasVolArc = await _context.Receta
                .AsNoTracking()
                .Where(r => r.Parametro == "VolArc" && r.Estado)
                .ToListAsync();

            var resumenes = registros
                .GroupBy(r => new
                {
                    IdMaquina = r.IdentificadorId ?? 0,
                    Salida = r.Salida ?? 0
                })
                .Select(g =>
                {
                    int n = g.Count();
                    double mediaCorr = g.Average(x => (double)(x.Corriente ?? 0));
                    double desvCorr = CalcularDesviacionEstandar(g.Select(x => (double)(x.Corriente ?? 0)), mediaCorr);

                    double mediaVol = g.Average(x => (double)(x.VolArc ?? 0));
                    double desvVol = CalcularDesviacionEstandar(g.Select(x => (double)(x.VolArc ?? 0)), mediaVol);

                    var receta = recetasVolArc.FirstOrDefault(rc =>
                        rc.IdMaquina == g.Key.IdMaquina && rc.Salida == g.Key.Salida);

                    double? cp = null;
                    double? cpk = null;

                    if (receta != null && desvVol > 0)
                    {
                        double lsl = (double)receta.MinVal;
                        double usl = (double)receta.MaxVal;
                        cp = Math.Round((usl - lsl) / (6.0 * desvVol), 2);
                        double cpu = (usl - mediaVol) / (3.0 * desvVol);
                        double cpl = (mediaVol - lsl) / (3.0 * desvVol);
                        cpk = Math.Round(Math.Min(cpu, cpl), 2);
                    }

                    return new ResumenCeldaSpcDto
                    {
                        IdMaquina = g.Key.IdMaquina,
                        NombreCelda = maquinas.GetValueOrDefault(g.Key.IdMaquina, $"Celda #{g.Key.IdMaquina}"),
                        Salida = g.Key.Salida,
                        TotalDisparos = n,
                        TotalOk = g.Count(x => x.EstatusCalidad == "OK"),
                        TotalNok = g.Count(x => x.EstatusCalidad != "OK"),
                        MediaCorriente = Math.Round(mediaCorr, 1),
                        DesvEstCorriente = Math.Round(desvCorr, 2),
                        MediaVolArc = Math.Round(mediaVol, 2),
                        DesvEstVolArc = Math.Round(desvVol, 2),
                        LslVolArc = receta != null ? (double)receta.MinVal : null,
                        UslVolArc = receta != null ? (double)receta.MaxVal : null,
                        CpVolArc = cp,
                        CpkVolArc = cpk
                    };
                })
                .OrderBy(r => r.NombreCelda)
                .ThenBy(r => r.Salida)
                .ToList();

            var viewModel = new ComparativaPaginaViewModel
            {
                Filtros = filtros,
                Resumenes = resumenes,
                MaquinasDisponibles = maquinas,
                UltimosDisparos = registros.Take(2000).Select(p =>
                {
                    int idMaq = p.IdentificadorId ?? 0;
                    return new DisparoDetalleDto
                    {
                        IdRegistro = p.IdRegistro,
                        Celda = maquinas.GetValueOrDefault(idMaq, $"Celda #{idMaq}"),
                        Salida = p.Salida ?? 0,
                        NumSol = p.NumSol ?? 0,
                        Corriente = p.Corriente ?? 0,
                        Energia = p.Energia ?? 0,
                        Tiempo = p.Tiempo ?? 0,
                        Penetracion = p.Penetracion ?? 0,
                        VolArc = p.VolArc ?? 0,
                        EstatusCalidad = p.EstatusCalidad ?? "OK",
                        DetallesFallas = p.DetallesFallas ?? "-",
                        Fecha = p.Fecha ?? DateTime.MinValue
                    };
                }).ToList()
            };

            return View(viewModel);
        }

        // =========================================================================
        // 2. TABLERO GERENCIAL (TURNOS, PARETO 80/20 Y COMPORTAMIENTO HORARIO)
        // =========================================================================
        [HttpGet]
        public async Task<IActionResult> Gerencial(DateTime? fechaInicio, DateTime? fechaFin, string turno = "TODOS")
        {
            var inicio = fechaInicio ?? DateTime.Today.AddDays(-7);
            var fin = fechaFin ?? DateTime.Now;

            var maquinasInfo = await _context.Maquinas
                .AsNoTracking()
                .Where(m => m.Activo)
                .ToListAsync();

            var conteoNombres = maquinasInfo
                .GroupBy(m => m.Celda ?? m.IdMaquina)
                .ToDictionary(g => g.Key, g => g.Count());

            string EtiquetaEquipo(int idMaq)
            {
                var m = maquinasInfo.FirstOrDefault(x => x.Id == idMaq);
                if (m == null) return $"Celda #{idMaq}";
                string baseName = m.Celda ?? m.IdMaquina;
                return conteoNombres.GetValueOrDefault(baseName, 0) > 1
                    ? $"{baseName} (ID {m.Id})"
                    : baseName;
            }

            var recetasVolArc = await _context.Receta
                .AsNoTracking()
                .Where(r => r.Parametro == "VolArc" && r.Estado)
                .ToListAsync();

            var registrosRaw = await _context.Parametros
                .AsNoTracking()
                .Where(p => p.Fecha.HasValue && p.Fecha.Value >= inicio && p.Fecha.Value <= fin && p.IdentificadorId.HasValue)
                .Select(p => new
                {
                    IdMaquina = p.IdentificadorId!.Value,
                    Salida = p.Salida ?? 0,
                    Fecha = p.Fecha!.Value,
                    VolArc = (double)(p.VolArc ?? 0),
                    Estatus = p.EstatusCalidad ?? "OK",
                    Fallas = p.DetallesFallas ?? ""
                })
                .Take(25000)
                .ToListAsync();

            static string ObtenerTurno(DateTime dt)
            {
                if (dt.Hour >= 6 && dt.Hour < 14) return "Turno 1";
                if (dt.Hour >= 14 && dt.Hour < 22) return "Turno 2";
                return "Turno 3";
            }

            var filtrados = registrosRaw
                .Select(r => new
                {
                    r.IdMaquina,
                    Equipo = EtiquetaEquipo(r.IdMaquina),
                    Linea = maquinasInfo.FirstOrDefault(m => m.Id == r.IdMaquina)?.Linea ?? "Sin Línea",
                    Turno = ObtenerTurno(r.Fecha),
                    r.Salida,
                    r.Fecha,
                    r.VolArc,
                    r.Estatus,
                    r.Fallas
                })
                .Where(r => string.IsNullOrEmpty(turno) || turno == "TODOS" || r.Turno == turno)
                .ToList();

            // Agrupación por Celda y Turno
            var resumenTurnos = filtrados
                .GroupBy(r => new { r.IdMaquina, r.Equipo, r.Linea, r.Turno })
                .Select(g =>
                {
                    // Calcular Cpk promedio de las salidas activas del turno
                    var cpksSalidas = g.GroupBy(s => s.Salida)
                        .Select(sg =>
                        {
                            var rec = recetasVolArc.FirstOrDefault(rc => rc.IdMaquina == g.Key.IdMaquina && rc.Salida == sg.Key);
                            double desv = CalcularDesviacionEstandar(sg.Select(x => x.VolArc), sg.Average(x => x.VolArc));
                            if (rec == null || desv <= 0) return (double?)null;

                            double media = sg.Average(x => x.VolArc);
                            double cpu = ((double)rec.MaxVal - media) / (3.0 * desv);
                            double cpl = (media - (double)rec.MinVal) / (3.0 * desv);
                            return Math.Min(cpu, cpl);
                        })
                        .Where(v => v.HasValue)
                        .Select(v => v!.Value)
                        .ToList();

                    return new ResumenTurnoCeldaDto
                    {
                        Equipo = g.Key.Equipo,
                        Linea = g.Key.Linea,
                        Turno = g.Key.Turno,
                        Disparos = g.Count(),
                        Ok = g.Count(x => x.Estatus == "OK"),
                        Nok = g.Count(x => x.Estatus != "OK"),
                        CpkPromedio = cpksSalidas.Any() ? Math.Round(cpksSalidas.Average(), 2) : 0
                    };
                })
                .OrderBy(r => r.Equipo)
                .ThenBy(r => r.Turno)
                .ToList();

            // Diagrama de Pareto 80/20 de fallas NOK
            var disparosNok = filtrados.Where(r => r.Estatus != "OK").ToList();
            int totalNok = disparosNok.Count;
            int acumulado = 0;

            var paretoFallas = disparosNok
                .GroupBy(r => ClasificarCausaFalla(r.Fallas))
                .Select(g => new { Categoria = g.Key, Cantidad = g.Count() })
                .OrderByDescending(x => x.Cantidad)
                .Select(x =>
                {
                    acumulado += x.Cantidad;
                    return new ParetoFallaDto
                    {
                        Categoria = x.Categoria,
                        Cantidad = x.Cantidad,
                        PorcentajeIndividual = totalNok > 0 ? Math.Round((double)x.Cantidad / totalNok * 100, 1) : 0,
                        PorcentajeAcumulado = totalNok > 0 ? Math.Round((double)acumulado / totalNok * 100, 1) : 0
                    };
                })
                .ToList();

            // Distribución horaria (00:00 a 23:00)
            var incidenciasHorarias = Enumerable.Range(0, 24)
                .Select(h =>
                {
                    var enHora = filtrados.Where(r => r.Fecha.Hour == h).ToList();
                    return new IncidenciaHorariaDto
                    {
                        Hora = $"{h:00}:00",
                        DisparosOk = enHora.Count(x => x.Estatus == "OK"),
                        DisparosNok = enHora.Count(x => x.Estatus != "OK")
                    };
                })
                .ToList();

            var peorTurno = resumenTurnos
                .GroupBy(r => r.Turno)
                .Select(g => new { Turno = g.Key, Nok = g.Sum(x => x.Nok) })
                .OrderByDescending(x => x.Nok)
                .FirstOrDefault();

            var peorCelda = resumenTurnos
                .GroupBy(r => r.Equipo)
                .Select(g => new { Equipo = g.Key, Nok = g.Sum(x => x.Nok) })
                .OrderByDescending(x => x.Nok)
                .FirstOrDefault();

            var vm = new GerencialViewModel
            {
                FechaInicio = inicio,
                FechaFin = fin,
                TurnoSeleccionado = turno,
                TotalDisparos = filtrados.Count,
                TotalOk = filtrados.Count(x => x.Estatus == "OK"),
                TotalNok = totalNok,
                TurnoMayorIncidencia = peorTurno != null && peorTurno.Nok > 0
                    ? $"{peorTurno.Turno} ({peorTurno.Nok} NOK)"
                    : "Sin incidencias NOK",
                CeldaMayorMerma = peorCelda != null && peorCelda.Nok > 0
                    ? $"{peorCelda.Equipo} ({peorCelda.Nok} NOK)"
                    : "Sin merma registrada",
                ResumenTurnos = resumenTurnos,
                ParetoFallas = paretoFallas,
                IncidenciasHorarias = incidenciasHorarias
            };

            return View(vm);
        }

        // =========================================================================
        // 3. ANÁLISIS PREDICTIVO (EJECUTA emhart.sp_Prediccion_Deriva EN SQL)
        // =========================================================================
        [HttpGet]
        public async Task<IActionResult> Predictivo()
        {
            var evaluaciones = new List<AlertaPredictivaDto>();
            var rawRows = new List<(string Clave, int IdMaq, string AreaCelda, int Salida, double Actual, double Lsl, double Usl, double Pendiente, int? Rul, string Riesgo, string Accion)>();

            var conn = _context.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
                await conn.OpenAsync();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "emhart.sp_Prediccion_Deriva";
                cmd.CommandType = CommandType.StoredProcedure;

                var param = cmd.CreateParameter();
                param.ParameterName = "@VentanaDisparos";
                param.Value = 100;
                cmd.Parameters.Add(param);

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    rawRows.Add((
                        Clave: reader.GetString(reader.GetOrdinal("ClaveSerie")),
                        IdMaq: reader.GetInt32(reader.GetOrdinal("IdMaquina")),
                        AreaCelda: reader.GetString(reader.GetOrdinal("AreaCelda")),
                        Salida: reader.GetInt32(reader.GetOrdinal("Salida")),
                        Actual: reader.GetDouble(reader.GetOrdinal("ValorActual")),
                        Lsl: reader.GetDouble(reader.GetOrdinal("Lsl")),
                        Usl: reader.GetDouble(reader.GetOrdinal("Usl")),
                        Pendiente: reader.GetDouble(reader.GetOrdinal("PendientePorDisparo")),
                        Rul: reader.IsDBNull(reader.GetOrdinal("DisparosRestantes")) ? null : reader.GetInt32(reader.GetOrdinal("DisparosRestantes")),
                        Riesgo: reader.GetString(reader.GetOrdinal("NivelRiesgo")),
                        Accion: reader.GetString(reader.GetOrdinal("AccionRecomendada"))
                    ));
                }
            }
            // Consultar diagnósticos multivariables generados por Python (Isolation Forest)
            var anomaliasIa = new Dictionary<(int IdMaq, int Salida), (double Puntaje, bool EsAnomalia, string Variable, string Diagnostico, DateTime FechaEval)>();
            using (var cmdIa = conn.CreateCommand())
            {
                cmdIa.CommandText = @"
                    IF OBJECT_ID('emhart.analisis_anomalias', 'U') IS NOT NULL
                    BEGIN
                        SELECT IdMaquina, Salida, PuntajeAnomalia, EsAnomalia, VariablePrincipal, DiagnosticoIA, FechaEvaluacion
                        FROM emhart.analisis_anomalias;
                    END";

                using var readerIa = await cmdIa.ExecuteReaderAsync();
                while (await readerIa.ReadAsync())
                {
                    int idM = Convert.ToInt32(readerIa.GetValue(0));
                    int sal = Convert.ToInt32(readerIa.GetValue(1));
                    anomaliasIa[(idM, sal)] = (
                        Puntaje: Convert.ToDouble(readerIa.GetValue(2)),
                        EsAnomalia: Convert.ToBoolean(readerIa.GetValue(3)),
                        Variable: readerIa.IsDBNull(4) ? "N/A" : readerIa.GetString(4),
                        Diagnostico: readerIa.IsDBNull(5) ? "Sin detalle" : readerIa.GetString(5),
                        FechaEval: readerIa.GetDateTime(6)
                    );
                }
            }

            // Diferenciar nombres repetidos (ej. DECKLID ID 2 vs DECKLID ID 3)
            var conteoNombres = rawRows
                .Select(r => new { r.IdMaq, r.AreaCelda })
                .Distinct()
                .GroupBy(x => x.AreaCelda)
                .ToDictionary(g => g.Key, g => g.Count());

            string FormatearEquipo(int idMaq, string area) =>
                conteoNombres.GetValueOrDefault(area, 0) > 1 ? $"{area} (ID {idMaq})" : area;

            foreach (var r in rawRows)
            {
                bool tieneIa = anomaliasIa.TryGetValue((r.IdMaq, r.Salida), out var ia);

                evaluaciones.Add(new AlertaPredictivaDto
                {
                    ClaveSerie = r.Clave,
                    Equipo = FormatearEquipo(r.IdMaq, r.AreaCelda),
                    Salida = r.Salida,
                    ParametroMonitoreado = "VolArc (V)",
                    ValorActual = r.Actual,
                    Lsl = r.Lsl,
                    Usl = r.Usl,
                    PendientePorDisparo = r.Pendiente,
                    DisparosRestantesEstimados = r.Rul,
                    NivelRiesgo = r.Riesgo,
                    AccionRecomendada = r.Accion,
                    PuntajeAnomaliaIa = tieneIa ? ia.Puntaje : null,
                    EsAnomaliaIa = tieneIa && ia.EsAnomalia,
                    VariableAnomalaIa = tieneIa ? ia.Variable : null,
                    DiagnosticoIa = tieneIa ? ia.Diagnostico : "Pendiente de evaluación Python",
                    FechaEvaluacionIa = tieneIa ? ia.FechaEval : null
                });
            }

            // Construir series históricas + proyección lineal (+40 disparos) para la gráfica
            var series = new Dictionary<string, SerieProyeccionDto>();
            var etiquetasHorizonte = new List<string>
            {
                "-90", "-80", "-70", "-60", "-50", "-40", "-30", "-20", "-10", "Actual",
                "+10", "+20", "+30", "+40"
            };

            foreach (var ev in evaluaciones.Where(e => e.Usl > e.Lsl))
            {
                var partes = ev.ClaveSerie.Split('_');
                int idMaq = int.Parse(partes[1]);

                var ultimos100 = await _context.Parametros
                    .AsNoTracking()
                    .Where(p => p.IdentificadorId == idMaq && p.Salida == ev.Salida && p.VolArc.HasValue)
                    .OrderByDescending(p => p.Fecha)
                    .ThenByDescending(p => p.IdRegistro)
                    .Select(p => (double)p.VolArc!.Value)
                    .Take(100)
                    .ToListAsync();

                ultimos100.Reverse(); // Orden cronológico antiguo -> reciente

                var valoresReales = new List<double?>();
                int total = ultimos100.Count;

                // 10 puntos históricos muestreados cada 10 disparos
                for (int i = 0; i < 10; i++)
                {
                    int idx = (int)Math.Round(i * (total - 1) / 9.0);
                    valoresReales.Add(total > 0 ? Math.Round(ultimos100[idx], 2) : ev.ValorActual);
                }
                valoresReales.AddRange(new double?[] { null, null, null, null });

                // 4 puntos futuros proyectados mediante y = ValorActual + (m * deltaDisparos)
                var valoresProyectados = new List<double?> { null, null, null, null, null, null, null, null, null, ev.ValorActual };
                for (int step = 10; step <= 40; step += 10)
                {
                    valoresProyectados.Add(Math.Round(ev.ValorActual + (ev.PendientePorDisparo * step), 2));
                }

                series[ev.ClaveSerie] = new SerieProyeccionDto
                {
                    Titulo = $"{ev.Equipo} — Salida {ev.Salida} ({ev.NivelRiesgo})",
                    Unidad = "V",
                    Lsl = ev.Lsl,
                    Usl = ev.Usl,
                    Etiquetas = etiquetasHorizonte,
                    ValoresReales = valoresReales,
                    ValoresProyectados = valoresProyectados
                };
            }

            var vm = new PredictivoViewModel
            {
                SalidasRiesgoInminente = evaluaciones.Count(x => x.NivelRiesgo == "RIESGO"),
                SalidasDerivaModerada = evaluaciones.Count(x => x.NivelRiesgo == "ADVERTENCIA"),
                SalidasEstables = evaluaciones.Count(x => x.NivelRiesgo == "ESTABLE"),
                Evaluaciones = evaluaciones,
                SeriesProyeccion = series
            };

            return View(vm);
        }

        private static string ClasificarCausaFalla(string detalles)
        {
            if (string.IsNullOrWhiteSpace(detalles) || detalles == "-")
                return "Otra Falla / Alarma Controlador";

            string txt = detalles.ToUpperInvariant();
            if (txt.Contains("VOLARC") || txt.Contains("VOLTAJE")) return "Voltaje de Arco fuera de rango";
            if (txt.Contains("CORRIENTE")) return "Corriente fuera de rango";
            if (txt.Contains("PENETRA")) return "Falla de Penetración";
            if (txt.Contains("ELEVA") || txt.Contains("CAIDA")) return "Desviación Mecánica (Elevación/Caída)";
            if (txt.Contains("ENERG")) return "Energía fuera de rango";
            return "Otra Falla / Alarma Controlador";
        }

        private static double CalcularDesviacionEstandar(IEnumerable<double> valores, double media)
        {
            var lista = valores.ToList();
            if (lista.Count <= 1) return 0;
            double sumaCuadrados = lista.Sum(v => Math.Pow(v - media, 2));
            return Math.Sqrt(sumaCuadrados / (lista.Count - 1));
        }
    }
}