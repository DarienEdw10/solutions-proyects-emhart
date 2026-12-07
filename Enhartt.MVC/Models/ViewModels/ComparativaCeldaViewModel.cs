namespace Enhartt.MVC.Models.ViewModels
{
    public class ComparativaFiltroViewModel
    {
        public List<int> IdsMaquinas { get; set; } = new();
        public int? Salida { get; set; }
        public string? Estatus { get; set; } = "TODOS";
        public DateTime FechaInicio { get; set; } = DateTime.Today.AddDays(-2);
        public DateTime FechaFin { get; set; } = DateTime.Now;
    }

    public class ResumenCeldaSpcDto
    {
        public int IdMaquina { get; set; }
        public string CodigoMaquina { get; set; } = string.Empty; // Ej. CELDA-01
        public string AreaCelda { get; set; } = string.Empty;     // Ej. WHEEL HOUSE
        public string NombreCelda { get; set; } = string.Empty;   // Ej. CELDA-01 · WHEEL HOUSE
        public int Salida { get; set; }
        public int TotalDisparos { get; set; }
        public int TotalOk { get; set; }
        public int TotalNok { get; set; }
        public double PorcentajeCalidad => TotalDisparos > 0 ? Math.Round((double)TotalOk / TotalDisparos * 100, 2) : 0;

        // Estadísticos de Corriente (A)
        public double MediaCorriente { get; set; }
        public double DesvEstCorriente { get; set; }

        // Estadísticos de Voltaje de Arco (V) y Capacidad
        public double MediaVolArc { get; set; }
        public double DesvEstVolArc { get; set; }
        public double? LslVolArc { get; set; }
        public double? UslVolArc { get; set; }
        public double? CpVolArc { get; set; }
        public double? CpkVolArc { get; set; }

        public string DictamenCapacidad => CpkVolArc == null ? "Sin receta activa"
            : CpkVolArc >= 1.33 ? "Proceso Capaz (Cpk ≥ 1.33)"
            : CpkVolArc >= 1.00 ? "Capacidad Marginal (1.00 – 1.32)"
            : "Fuera de Control (Cpk < 1.00)";
    }

    public class DisparoDetalleDto
    {
        public long IdRegistro { get; set; }
        public string Celda { get; set; } = string.Empty;
        public int Salida { get; set; }
        public int NumSol { get; set; }
        public int Corriente { get; set; }
        public int Energia { get; set; }
        public int Tiempo { get; set; }
        public int Penetracion { get; set; }
        public int VolArc { get; set; }
        public string EstatusCalidad { get; set; } = "OK";
        public string DetallesFallas { get; set; } = "-";
        public DateTime Fecha { get; set; }
    }

    public class ComparativaPaginaViewModel
    {
        public ComparativaFiltroViewModel Filtros { get; set; } = new();
        public List<ResumenCeldaSpcDto> Resumenes { get; set; } = new();
        public List<DisparoDetalleDto> UltimosDisparos { get; set; } = new();
        public Dictionary<int, string> MaquinasDisponibles { get; set; } = new();
    }
}