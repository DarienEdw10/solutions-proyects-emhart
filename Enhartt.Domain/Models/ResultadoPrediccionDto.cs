namespace Enhartt.Domain.Models;

public class ResultadoPrediccionDto
{
    public string Diagnostico { get; set; } = string.Empty;
    public double Pendiente_m { get; set; }
    public double Interseccion_b { get; set; }
    public double UltimoValorRegistrado { get; set; }
    public double LSL_Receta { get; set; }
    public double USL_Receta { get; set; }
    public int DisparosRestantesParaFalla { get; set; }
}