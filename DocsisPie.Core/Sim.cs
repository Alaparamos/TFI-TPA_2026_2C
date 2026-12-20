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
    public Queue<double> HQreal = new();  // retardo real de la cola (con la velocidad real del canal) [ms]
    public Queue<double> HQdProm = new(); // retardo estimado promediado en la ventana de la banda [ms]
    private readonly Queue<double> ventanaQd = new();   // últimas muestras del retardo estimado (para el promedio)
    private double sumaVentana;                         // suma de esas muestras

    // --- Fallo: el retardo real sale de la banda y no vuelve (mientras la casilla "Fallo" está tildada) ---
    public double? TFallo;               // instante en que el retardo real salió de la banda y se confirmó el fallo [s] (null = sin fallo)
    public bool EnFallo => TFallo.HasValue;
    private double? inicioExcursionS;    // instante en que el retardo real pasó el límite superior (null = está adentro)
    private int maxMuestras;

    // --- Banda admisible: porcentaje de muestras del retardo dentro de [BandaInfMs, BandaSupMs] ---
    // Empieza a contar a los Parametros.BandaInicioS segundos (deja afuera el arranque).
    public bool MidiendoBanda;       // ¿ya empezó la medición?
    public long MuestrasBanda;       // muestras contadas desde que empezó
    public long MuestrasDentro;      // de ellas, cuántas cayeron dentro de la banda
    public long MuestrasArriba;      // cuántas quedaron por encima del límite superior
    public long MuestrasAbajo;       // cuántas quedaron por debajo del límite inferior
    private double sumaRetardoMs;    // suma de las muestras del retardo (para el promedio) [ms]

    /// <summary>Retardo promedio desde que empezó la medición [ms] (0 si todavía no empezó).</summary>
    public double RetardoPromedioMs => MuestrasBanda > 0 ? sumaRetardoMs / MuestrasBanda : 0.0;

    /// <summary>Porcentaje del tiempo dentro de la banda (0 si todavía no empezó a medir).</summary>
    public double PorcentajeBanda => Porcentaje(MuestrasDentro);
    /// <summary>Porcentaje del tiempo por encima de la banda (retardo mayor al límite superior).</summary>
    public double PorcentajeArriba => Porcentaje(MuestrasArriba);
    /// <summary>Porcentaje del tiempo por debajo de la banda (retardo menor al límite inferior).</summary>
    public double PorcentajeAbajo => Porcentaje(MuestrasAbajo);
    private double Porcentaje(long n) => MuestrasBanda > 0 ? 100.0 * n / MuestrasBanda : 0.0;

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
        foreach (var h in new[] { HT, HQd, HDp, HQ, HTput, HErr, HProbI, HProbP, HPert, HQreal, HQdProm })
            h.Clear();
        LimpiarFallo();
        ventanaQd.Clear();
        sumaVentana = 0.0;
        MidiendoBanda = false;
        MuestrasBanda = MuestrasDentro = MuestrasArriba = MuestrasAbajo = 0;
        sumaRetardoMs = 0.0;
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
            double qrealMs = Proceso.RetardoCola() * 1000.0;   // retardo real (el que sufren los paquetes)
            Agregar(HQreal, qrealMs);
            Agregar(HPert, qrealMs - qdMs);
            double qdProm = PromediarVentana(qdMs);
            Agregar(HQdProm, qdProm);
            ContarBanda(qdMs, qdProm);
            DetectarFallo(qrealMs);
        }
    }

    /// <summary>Borra la marca de fallo (al reiniciar o al tildar la casilla de nuevo).</summary>
    public void LimpiarFallo()
    {
        TFallo = null;
        inicioExcursionS = null;
    }

    /// <summary>
    /// Declara el fallo si, con la casilla "Fallo" activa, el retardo REAL [ms] queda arriba del límite
    /// superior de la banda durante FalloConfirmaS segundos seguidos. La marca queda en el instante en que
    /// salió de la banda. Una vez declarado no se retira hasta reiniciar o volver a tildar la casilla.
    /// </summary>
    private void DetectarFallo(double qrealMs)
    {
        if (!Parametros.FalloOn)
        {
            inicioExcursionS = null;     // sin fallo activo no se evalúa (el pulso de 10 s no cuenta)
            return;
        }
        if (TFallo.HasValue)
            return;                      // ya declarado

        if (qrealMs <= Parametros.BandaSupMs)
        {
            inicioExcursionS = null;     // volvió a la banda: se cancela la cuenta
            return;
        }
        inicioExcursionS ??= T;
        if (T - inicioExcursionS.Value >= Parametros.FalloConfirmaS)
            TFallo = inicioExcursionS;
    }

    /// <summary>
    /// Promedio móvil del retardo estimado [ms] en los últimos Parametros.BandaVentanaMs.
    /// Es lo que percibe una aplicación (que no ve el retardo de cada paquete, sino su promedio
    /// en fracciones de segundo). Con BandaVentanaMs = 0 devuelve la muestra sin promediar.
    /// </summary>
    private double PromediarVentana(double qdMs)
    {
        int n = Math.Max(1, (int)Math.Round(Parametros.BandaVentanaMs / (Config.DT * Config.MUESTREO_PASOS * 1000.0)));
        ventanaQd.Enqueue(qdMs);
        sumaVentana += qdMs;
        while (ventanaQd.Count > n)
            sumaVentana -= ventanaQd.Dequeue();
        return sumaVentana / ventanaQd.Count;
    }

    /// <summary>
    /// Cuenta si el retardo cae dentro de la banda admisible. La banda se evalúa sobre el retardo
    /// promediado en la ventana (qdPromMs); el promedio general usa la muestra sin promediar (qdMs).
    /// </summary>
    private void ContarBanda(double qdMs, double qdPromMs)
    {
        if (T < Parametros.BandaInicioS)
            return;                      // todavía no: se deja afuera el arranque
        MidiendoBanda = true;

        MuestrasBanda++;
        sumaRetardoMs += qdMs;
        if (qdPromMs > Parametros.BandaSupMs)
            MuestrasArriba++;
        else if (qdPromMs < Parametros.BandaInfMs)
            MuestrasAbajo++;
        else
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
