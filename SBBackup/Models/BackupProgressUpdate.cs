namespace SBBackup.Models;

public sealed class BackupProgressUpdate
{
    /// <summary>
    /// Porcentaje GENERAL aproximado (etapas a partes iguales). Lo usan quienes sólo necesitan
    /// un número (p. ej. el backup previo de «Aplicar script»). La barra del Backup usa los
    /// campos de etapa de abajo, que son los que reflejan el trabajo real.
    /// </summary>
    public int Percent { get; init; }
    public string Status { get; init; } = "";
    public int StepIndex { get; init; }
    public int StepCount { get; init; }
    public bool IsFinalizing { get; init; }

    /// <summary>Etapa actual (0-based) y total de etapas con progreso propio.</summary>
    public int StageIndex { get; init; }
    public int StageCount { get; init; } = 1;
    public string StageName { get; init; } = "";

    /// <summary>Trabajo hecho / total DE ESTA ETAPA, en bytes (peso real, no «pasos»).</summary>
    public double DoneUnits { get; init; }
    public double TotalUnits { get; init; }

    /// <summary>True cuando no hay un % real que mostrar (la barra pasa a modo indeterminado).</summary>
    public bool Indeterminate { get; init; }
}
