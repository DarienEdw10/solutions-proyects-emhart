namespace Enhartt.MVC.Models.ViewModels
{
    // =========================================================
    // VIEWMODELS PARA TABLERO GERENCIAL (/Analitica/Gerencial)
    // =========================================================
    public class GerencialViewModel
    {
        public DateTime FechaInicio { get; set; } = DateTime.Today.AddDays(-7);
        public DateTime FechaFin { get; set; } = DateTime.Now;
        public string TurnoSeleccionado { get; set; } = "TODOS";

        // KPIs Ejecutivos
        public int TotalDisparos { get; set; }
        public int TotalOk { get; set; }
        public int TotalNok { get; set; }
        public double PorcentajeCalidadGlobal => TotalDisparos > 0
            ? Math.Round((double)TotalOk / TotalDisparos * 100, 2) : 0;
        public string TurnoMayorIncidencia { get; set; } = "-";
        public string CeldaMayorMerma { get; set; } = "-";

        public List<ResumenTurnoCeldaDto> ResumenTurnos { get; set; } = new();
        public List<ParetoFallaDto> ParetoFallas { get; set; } = new();
        public List<IncidenciaHorariaDto> IncidenciasHorarias { get; set; } = new();
    }

    public class ResumenTurnoCeldaDto
    {
        public string Equipo { get; set; } = string.Empty;
        public string Linea { get; set; } = string.Empty;
        public string Turno { get; set; } = string.Empty;
        public int Disparos { get; set; }
        public int Ok { get; set; }
        public int Nok { get; set; }
        public double PctCalidad => Disparos > 0 ? Math.Round((double)Ok / Disparos * 100, 2) : 0;
        public double CpkPromedio { get; set; }
    }

    public class ParetoFallaDto
    {
        public string Categoria { get; set; } = string.Empty;
        public int Cantidad { get; set; }
        public double PorcentajeIndividual { get; set; }
        public double PorcentajeAcumulado { get; set; }
    }

    public class IncidenciaHorariaDto
    {
        public string Hora { get; set; } = string.Empty;
        public int DisparosOk { get; set; }
        public int DisparosNok { get; set; }
    }

    // =========================================================
    // VIEWMODELS PARA ANÁLISIS PREDICTIVO (/Analitica/Predictivo)
    // =========================================================
    public class PredictivoViewModel
    {
        public int SalidasRiesgoInminente { get; set; }
        public int SalidasDerivaModerada { get; set; }
        public int SalidasEstables { get; set; }

        public List<AlertaPredictivaDto> Evaluaciones { get; set; } = new();
        public Dictionary<string, SerieProyeccionDto> SeriesProyeccion { get; set; } = new();
    }

    public class AlertaPredictivaDto
    {
        public string ClaveSerie { get; set; } = string.Empty; // Ej. CELDA-02_S2
        public string Equipo { get; set; } = string.Empty;
        public int Salida { get; set; }
        public string ParametroMonitoreado { get; set; } = "VolArc (V)";
        public double ValorActual { get; set; }
        public double Lsl { get; set; }
        public double Usl { get; set; }
        public double PendientePorDisparo { get; set; } // m (ej. +0.042 V/disparo)
        public int? DisparosRestantesEstimados { get; set; } // RUL
        public string NivelRiesgo { get; set; } = "ESTABLE"; // RIESGO, ADVERTENCIA, ESTABLE
        public string AccionRecomendada { get; set; } = string.Empty;
    
        // Resultados de Detección de Anomalías Multivariable (Python Isolation Forest)
        public double? PuntajeAnomaliaIa { get; set; }
        public bool EsAnomaliaIa { get; set; }
        public string? VariableAnomalaIa { get; set; }
        public string? DiagnosticoIa { get; set; }
        public DateTime? FechaEvaluacionIa { get; set; }
    }

    public class SerieProyeccionDto
    {
        public string Titulo { get; set; } = string.Empty;
        public string Unidad { get; set; } = "V";
        public double Lsl { get; set; }
        public double Usl { get; set; }
        public List<string> Etiquetas { get; set; } = new();
        public List<double?> ValoresReales { get; set; } = new();
        public List<double?> ValoresProyectados { get; set; } = new();
    }
}