namespace DocsisPie.Core;

/// <summary>
/// Parámetros ajustables desde el panel (por ejemplo, Parametros.TargetMs).
/// Son "static": hay una sola copia, compartida por todas las clases.
/// </summary>
public static class Parametros
{
    public static double TargetMs = 10.0;     // LATENCY_TARGET (10 ms por defecto)
    public static double TUpdateMs = 16.0;    // INTERVAL (16 ms)
    public static double Alpha = 0.25;        // A: ganancia sobre el error
    public static double Beta = 2.5;          // B: ganancia sobre la variación del retardo
    public static double MaxBurstMs = 142.0;  // MAX_BURST (150 ms - 8 ms)
    public static double MsrMbps = 10.0;      // Maximum Sustained Traffic Rate
    public static double PeakMbps = 20.0;     // Peak Traffic Rate
    public static double BurstKb = 500.0;     // Max Traffic Burst (profundidad del token bucket)
    public static double BufferMs = 250.0;    // BUFFER_SIZE expresado en ms a la tasa MSR
    public static int NFlows = 7;             // cantidad de flujos TCP
    public static double RttMs = 50.0;        // RTT base (sin encolamiento)
    public static bool PieOn = true;          // DOCSIS-PIE activo / solo tail drop
    public static bool Pausa = false;

    // --- Banda admisible del retardo (para medir qué porcentaje del tiempo queda adentro) ---
    public static double BandaInfMs = 5.0;    // límite inferior [ms]
    public static double BandaSupMs = 20.0;   // límite superior [ms]
    public static double BandaInicioS = 5.0;  // a partir de qué instante se cuenta [s]

    // --- Perturbación: caída de la capacidad del canal de subida (pulso rectangular) ---
    public static bool PertOn = false;          // casilla "Perturbación"
    public static double PertInicioS = 0.0;     // instante en que se tildó la casilla [s] (lo pone el Monitor)
    public static double PertDuracionS = 10.0;  // cuánto dura [s]
    public static double PertFactor = 0.5;      // capacidad = MSR × factor (0,2 = el 20 %; 0,5 = la mitad)
}
