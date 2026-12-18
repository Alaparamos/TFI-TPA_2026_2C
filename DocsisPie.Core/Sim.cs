namespace DocsisPie.Core;

/// <summary>
/// Lazo de control cerrado: conecta el proceso, el sensor, el controlador y el actuador.
/// </summary>
public class Sim
{
    public double T;                 // tiempo simulado [s]
    public long K;                   // cantidad de pasos simulados
    public Proceso Proceso = null!;  // (null! = "se asigna en Reset()")
    public Sensor Sensor = null!;
    public Controlador Controlador = null!;
    public Actuador Actuador = null!;
    public double NextUpdate;        // instante de la próxima ejecución del controlador [s]

    // Historial para los gráficos: una muestra cada 10 ms
    public Queue<double> HT = new(), HQd = new(), HDp = new(), HQ = new(), HTput = new();
    public Queue<double> HErr = new();   // señal de error e = retardo − target [ms]
    public Queue<double> HProbI = new(), HProbP = new();   // aporte integral (Ki) y proporcional (Kp) a la prob.
    public Queue<double> HPert = new();   // perturbación: retardo agregado por la caída del canal [ms]
    private int maxMuestras;

    // --- Banda admisible: porcentaje de muestras del retardo dentro de [BandaInfMs, BandaSupMs] ---
    // Empieza a contar cuando el AQM está ACTIVE, terminó la protección de ráfagas
    // y el retardo, después del pico del arranque, baja y entra en la banda.
    public bool MidiendoBanda;       // ¿ya empezó la medición?
    public double TInicioBanda;      // instante en que empezó [s]
    public long MuestrasBanda;       // muestras contadas desde que empezó
    public long MuestrasDentro;      // de ellas, cuántas cayeron dentro de la banda
    private bool proteccionEmpezo, proteccionTermino;
    private double picoRetardoMs;    // máximo del retardo después de la protección [ms]

    /// <summary>Porcentaje del tiempo dentro de la banda (0 si todavía no empezó a medir).</summary>
    public double PorcentajeBanda => MuestrasBanda > 0 ? 100.0 * MuestrasDentro / MuestrasBanda : 0.0;

    public Sim()
    {
        Reset();
    }

    public void Reset()
    {
        T = 0.0;
        K = 0;
        Proceso = new Proceso();
        Sensor = new Sensor();
        Controlador = new Controlador();
        Actuador = new Actuador(Controlador);
        NextUpdate = Parametros.TUpdateMs / 1000.0;
        maxMuestras = (int)(Config.VENTANA_S / (Config.DT * Config.MUESTREO_PASOS)) + 50;
        foreach (var h in new[] { HT, HQd, HDp, HQ, HTput, HErr, HProbI, HProbP, HPert })
            h.Clear();
        MidiendoBanda = false;
        TInicioBanda = 0.0;
        MuestrasBanda = MuestrasDentro = 0;
        proteccionEmpezo = proteccionTermino = false;
        picoRetardoMs = 0.0;
    }

    // --- Un paso de simulación (1 ms) ---------------------------------------
    public void Step()
    {
        bool pie = Parametros.PieOn;

        Proceso.Step(T, pie ? Actuador : null);
        T += Config.DT;
        K++;

        // Controlador: se ejecuta cada INTERVAL
        if (pie)
        {
            if (T >= NextUpdate)
            {
                double qdelay = Sensor.EstimateQdelay(Proceso);
                Controlador.CalculateDropProb(qdelay, Parametros.TargetMs / 1000.0);
                NextUpdate += Parametros.TUpdateMs / 1000.0;
            }
        }
        else
        {
            Controlador.Reset();
            Actuador.Reset();
            NextUpdate = T + Parametros.TUpdateMs / 1000.0;
        }

        // Banda: detectar el comienzo y el fin de la protección de ráfagas
        if (Controlador.State == EstadoAqm.ACTIVE && Controlador.BurstAllowance > 0)
            proteccionEmpezo = true;
        if (proteccionEmpezo && Controlador.BurstAllowance == 0)
            proteccionTermino = true;

        if (K % Config.MUESTREO_PASOS == 0)
        {
            double tput = Proceso.Served * 8 / (Config.DT * Config.MUESTREO_PASOS) / 1e6;
            Proceso.Served = 0.0;
            double qdMs = Sensor.EstimateQdelay(Proceso) * 1000.0;
            Agregar(HT, T);
            Agregar(HQd, qdMs);
            // Señal de error: lo que se mide menos lo que se quiere (igual que en el PI del Controlador)
            Agregar(HErr, qdMs - Parametros.TargetMs);
            Agregar(HDp, Controlador.DropProb);
            Agregar(HProbI, Controlador.ProbI);
            Agregar(HProbP, Controlador.ProbP);
            Agregar(HQ, Proceso.Q / Config.MSS);
            Agregar(HTput, tput);
            // Perturbación medida en retardo: real (con el canal caído) menos el que habría sin la caída.
            // Fuera del pulso las dos cuentas son iguales y da 0.
            Agregar(HPert, Proceso.RetardoCola() * 1000.0 - qdMs);
            ContarBanda(qdMs);
        }
    }

    /// <summary>Cuenta si la muestra del retardo [ms] cae dentro de la banda admisible.</summary>
    private void ContarBanda(double qdMs)
    {
        bool dentro = qdMs >= Parametros.BandaInfMs && qdMs <= Parametros.BandaSupMs;

        if (!MidiendoBanda)
        {
            if (!proteccionTermino || Controlador.State != EstadoAqm.ACTIVE)
                return;
            picoRetardoMs = Math.Max(picoRetardoMs, qdMs);
            // Empieza cuando el retardo baja del pico y entra en la banda
            // (si no hubo pico por encima de la banda, cuando entra bajando)
            bool bajando = picoRetardoMs > Parametros.BandaSupMs || qdMs < picoRetardoMs;
            if (!(dentro && bajando))
                return;
            MidiendoBanda = true;
            TInicioBanda = T;
        }

        MuestrasBanda++;
        if (dentro)
            MuestrasDentro++;
    }

    /// <summary>Throughput promedio del último segundo [Mbps].</summary>
    public double Throughput1s()
    {
        var datos = HTput.Skip(Math.Max(0, HTput.Count - 100)).ToList();
        return datos.Count > 0 ? datos.Average() : 0.0;
    }

    /// <summary>Agrega una muestra y descarta la más vieja si se pasa del máximo.</summary>
    private void Agregar(Queue<double> h, double valor)
    {
        h.Enqueue(valor);
        while (h.Count > maxMuestras)
            h.Dequeue();
    }
}
