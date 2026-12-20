namespace DocsisPie.Core;

/// <summary>
/// Perturbación: caída de la capacidad del canal de subida.
/// </summary>
public static class Perturbacion
{
    /// <summary>¿Está el pulso activo en el instante t [s]?</summary>
    public static bool Activa(double t) =>
        Parametros.PertOn &&
        t >= Parametros.PertInicioS &&
        t < Parametros.PertInicioS + Parametros.PertDuracionS;

    /// <summary>¿Está el fallo (perturbación persistente) activo en el instante t [s]?</summary>
    public static bool FalloActivo(double t) =>
        Parametros.FalloOn && t >= Parametros.FalloInicioS;

    /// <summary>
    /// Capacidad del canal en el instante t [bytes/s]. Sin pulso ni fallo: infinita (no limita).
    /// Si están los dos a la vez, vale la menor.
    /// </summary>
    public static double Capacidad(double t, double msr)
    {
        double cap = double.PositiveInfinity;
        if (Activa(t))
            cap = msr * Parametros.PertFactor;
        if (FalloActivo(t))
            cap = Math.Min(cap, msr * Parametros.FalloFactor);
        return cap;
    }
}
