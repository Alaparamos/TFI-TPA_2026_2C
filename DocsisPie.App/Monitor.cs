using DocsisPie.Core;
using ScottPlot.WinForms;

namespace DocsisPie.App;

/// <summary>
/// Monitor: muestra la simulación en gráficos y permite ajustarla desde un panel.
/// Es una ventana (Form) de Windows Forms.
///
/// EL LOOP es el Timer "reloj": cada 30 ms llama a Reloj_Tick,
/// que avanza la simulación y redibuja.
/// </summary>
public class Monitor : Form
{
    private readonly Sim sim;   // constante: siempre la misma simulación

    // --- Gráficos (ScottPlot) ---
    private readonly FormsPlot gRetardo = new();   // ax1: retardo de cola
    private readonly FormsPlot gError = new();     // señal de error e = retardo − target
    private readonly FormsPlot gProb = new();      // ax2: probabilidad de descarte
    private readonly FormsPlot gKi = new();        // aporte integral (Ki) a la prob. de descarte
    private readonly FormsPlot gKp = new();        // aporte proporcional (Kp) a la prob. de descarte
    private readonly FormsPlot gCola = new();      // ax3: cola en paquetes
    private readonly FormsPlot gPert = new();      // perturbación: retardo que agrega la caída del canal

    // Gráfico de la cola: oculto por ahora. Poner en true para volver a mostrarlo.
    private const bool MostrarCola = false;

    // Casilla DOCSIS-PIE: oculta por ahora (PIE sigue activo). Poner en true para volver a mostrarla.
    private const bool MostrarCasillaPie = false;

    // --- Controles ---
    private readonly System.Windows.Forms.Label titulo = new();
    private readonly Button bReset = new() { Text = "Reiniciar" };
    private readonly Button bPausa = new() { Text = "Pausa" };
    private readonly CheckBox chkPie = new() { Text = "DOCSIS-PIE" };
    private readonly CheckBox chkPert = new() { Text = "Perturbación" };
    private readonly CheckBox chkFallo = new() { Text = "Fallo (persistente)" };
    private readonly EtiquetaSinParpadeo lblBanda = new();   // porcentajes de la banda (debajo de "Factor")
    private int cuadrosBanda;                                // para actualizar los porcentajes ~3 veces por segundo

    /// <summary>
    /// Label con doble buffer (se dibuja aparte y se muestra de una vez: no parpadea)
    /// y con un marco azul alrededor.
    /// </summary>
    private class EtiquetaSinParpadeo : System.Windows.Forms.Label
    {
        public EtiquetaSinParpadeo()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);   // el texto
            using var marco = new Pen(Color.RoyalBlue, 2);
            e.Graphics.DrawRectangle(marco, 1, 1, Width - 2, Height - 2);
        }
    }

    // --- El loop ---
    private readonly System.Windows.Forms.Timer reloj = new() { Interval = Config.INTERVALO_MS };

    public Monitor(Sim sim)
    {
        this.sim = sim;
        Text = "Simulación DOCSIS-PIE (RFC 8034) - Teoría de Control";
        // Tamaño: 1200 × 950, pero sin pasarse de la pantalla (descontando la barra de tareas)
        var pantalla = Screen.PrimaryScreen!.WorkingArea;
        Width = Math.Min(1200, pantalla.Width);
        Height = Math.Min(950, pantalla.Height);
        StartPosition = FormStartPosition.CenterScreen;

        CrearPantalla();
        CrearBotones();

        reloj.Tick += Reloj_Tick;   // "cuando el reloj suene, llamá a Reloj_Tick"
        reloj.Start();
    }

    // =========================================================================
    // Armado de la pantalla
    // =========================================================================

    /// <summary>
    /// La ventana es una grilla de 3 filas: título / gráficos / panel de controles.
    /// Los gráficos van en dos columnas:
    ///   izquierda: retardo / error / prob. de descarte (y la cola, si MostrarCola = true)
    ///   derecha:   aporte integral (Ki) / aporte proporcional (Kp) / perturbación
    /// </summary>
    private void CrearPantalla()
    {
        var grilla = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        grilla.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));   // título
        grilla.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // gráficos
        grilla.RowStyles.Add(new RowStyle(SizeType.Absolute, 6 * 32 + 12));   // controles (6 sliders)

        titulo.Dock = DockStyle.Fill;
        titulo.TextAlign = ContentAlignment.MiddleCenter;
        titulo.Font = new Font("Segoe UI", 10);

        var graficos = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        graficos.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        graficos.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var izquierda = MostrarCola
            ? new[] { gRetardo, gError, gProb, gCola }
            : new[] { gRetardo, gError, gProb };
        // Las dos columnas tienen la misma cantidad de filas, así Ki queda alineado con el retardo
        // y Kp con el error (a la derecha sobra lugar abajo)
        graficos.Controls.Add(ColumnaGraficos(izquierda, izquierda.Length), 0, 0);
        graficos.Controls.Add(ColumnaGraficos(new[] { gKi, gKp, gPert }, izquierda.Length), 1, 0);

        grilla.Controls.Add(titulo, 0, 0);
        grilla.Controls.Add(graficos, 0, 1);
        grilla.Controls.Add(CrearPanelControles(), 0, 2);
        Controls.Add(grilla);
    }

    /// <summary>
    /// Apila gráficos uno debajo del otro en "filas" filas de la misma altura.
    /// Si hay menos gráficos que filas, las filas de abajo quedan vacías.
    /// </summary>
    private static Control ColumnaGraficos(FormsPlot[] lista, int filas)
    {
        var col = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = filas, Margin = new Padding(0) };
        for (int i = 0; i < filas; i++)
            col.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / filas));
        for (int i = 0; i < lista.Length; i++)
        {
            lista[i].Dock = DockStyle.Fill;
            col.Controls.Add(lista[i], 0, i);
        }
        return col;
    }

    /// <summary>
    /// Panel de abajo: tres columnas de sliders (controlador / planta / perturbación)
    /// y una de botones.
    /// </summary>
    private Control CrearPanelControles()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));

        // Cada slider recibe: texto, mínimo, máximo, paso, valor inicial y
        // qué hacer cuando cambia (una "lambda": v => Parametros.X = v).
        var izquierda = Columna(
            Slider("Target [ms]", 1, 50, 0.5, Parametros.TargetMs, v => Parametros.TargetMs = v),
            Slider("INTERVAL [ms]", 5, 50, 1, Parametros.TUpdateMs, v => Parametros.TUpdateMs = v),
            Slider("A (alpha) - Ki", 0, 1.5, 0.01, Parametros.Alpha, v => Parametros.Alpha = v),
            Slider("B (beta) - Kp", 0, 6, 0.05, Parametros.Beta, v => Parametros.Beta = v),
            Slider("MAX_BURST [ms]", 0, 300, 2, Parametros.MaxBurstMs, v => Parametros.MaxBurstMs = v),
            Slider("Buffer [ms @MSR]", 20, 1000, 10, Parametros.BufferMs, v => Parametros.BufferMs = v));

        var derecha = Columna(
            Slider("MSR [Mbps]", 1, 50, 1, Parametros.MsrMbps, v => Parametros.MsrMbps = v),
            Slider("Peak Rate [Mbps]", 1, 100, 1, Parametros.PeakMbps, v => Parametros.PeakMbps = v),
            Slider("Max Burst [KB]", 10, 5000, 10, Parametros.BurstKb, v => Parametros.BurstKb = v),
            Slider("Flujos TCP", 1, 50, 1, Parametros.NFlows, v => Parametros.NFlows = (int)v),
            Slider("RTT base [ms]", 10, 200, 5, Parametros.RttMs, v => Parametros.RttMs = v));

        // Perturbación: pulso de caída del canal. Arranca al tildar la casilla "Perturbación".
        var perturbacion = Columna(
            Slider("Duración [s]", 1, 60, 1, Parametros.PertDuracionS, v => Parametros.PertDuracionS = v),
            Slider("Factor (×MSR)", 0.05, 1, 0.05, Parametros.PertFactor, v => Parametros.PertFactor = v));

        // Debajo de "Factor": porcentaje del tiempo dentro, arriba y abajo de la banda
        // Recuadro de tamaño fijo, centrado en el espacio libre, con el texto centrado
        lblBanda.Anchor = AnchorStyles.None;   // sin anclar a ningún borde = queda centrado en su celda
        lblBanda.Size = new Size(240, 104);
        lblBanda.TextAlign = ContentAlignment.MiddleCenter;
        lblBanda.Font = new Font("Segoe UI", 9);
        perturbacion.Controls.Add(lblBanda, 0, 2);   // fila libre de la columna (la de relleno)
        ActualizarBanda();

        var botones = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown };
        bReset.Width = bPausa.Width = 110;
        bReset.Height = bPausa.Height = 32;
        chkPie.Checked = Parametros.PieOn;
        chkPie.AutoSize = true;
        chkPie.Visible = MostrarCasillaPie;
        botones.Controls.Add(bReset);
        botones.Controls.Add(bPausa);
        botones.Controls.Add(chkPie);
        chkPert.Checked = Parametros.PertOn;
        chkPert.AutoSize = true;
        botones.Controls.Add(chkPert);
        chkFallo.Checked = Parametros.FalloOn;
        chkFallo.AutoSize = true;
        botones.Controls.Add(chkFallo);

        panel.Controls.Add(izquierda, 0, 0);
        panel.Controls.Add(derecha, 1, 0);
        panel.Controls.Add(perturbacion, 2, 0);
        panel.Controls.Add(botones, 3, 0);
        return panel;
    }

    /// <summary>Apila varios sliders uno debajo del otro (filas de 32 px que ocupan todo el ancho).</summary>
    private static TableLayoutPanel Columna(params Control[] sliders)
    {
        var col = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = sliders.Length + 1, Margin = new Padding(0) };
        for (int i = 0; i < sliders.Length; i++)
        {
            col.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            col.Controls.Add(sliders[i], 0, i);
        }
        col.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // relleno abajo
        return col;
    }

    /// <summary>
    /// Arma un slider con su texto a la izquierda y su valor a la derecha.
    /// Detalle: el TrackBar de Windows solo maneja enteros, así que cuenta "pasos":
    /// valor = mínimo + pasos × paso.
    /// </summary>
    private static Control Slider(string texto, double min, double max, double paso,
                                  double inicial, Action<double> alCambiar)
    {
        var fila = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = new Padding(0) };
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 45));

        var etiqueta = new System.Windows.Forms.Label { Text = texto, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight };
        var valor = new System.Windows.Forms.Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        var barra = new TrackBar
        {
            Minimum = 0,
            Maximum = (int)Math.Round((max - min) / paso),
            Value = (int)Math.Round((inicial - min) / paso),
            TickStyle = TickStyle.None,
            AutoSize = false,
            Height = 26,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
        };

        double Leer() => min + barra.Value * paso;   // función local: pasos → valor real
        valor.Text = Leer().ToString("0.##");

        barra.ValueChanged += (_, _) =>
        {
            double v = Leer();
            valor.Text = v.ToString("0.##");
            alCambiar(v);              // escribe en Parametros
        };

        fila.Controls.Add(etiqueta, 0, 0);
        fila.Controls.Add(barra, 1, 0);
        fila.Controls.Add(valor, 2, 0);
        return fila;
    }

    // =========================================================================
    // Botones
    // =========================================================================
    private void CrearBotones()
    {
        bReset.Click += (_, _) =>
        {
            chkPert.Checked = false;   // al reiniciar se corta cualquier pulso en curso
            chkFallo.Checked = false;  // y también el fallo
            sim.Reset();
        };

        bPausa.Click += (_, _) =>
        {
            Parametros.Pausa = !Parametros.Pausa;
            bPausa.Text = Parametros.Pausa ? "Reanudar" : "Pausa";
        };

        chkPie.CheckedChanged += (_, _) => Parametros.PieOn = chkPie.Checked;
        // Perturbación: al tildar la casilla el pulso arranca AHORA (en el t actual)
        chkPert.CheckedChanged += (_, _) =>
        {
            if (chkPert.Checked)
                Parametros.PertInicioS = sim.T;
            Parametros.PertOn = chkPert.Checked;
        };
        // Fallo: al tildar la casilla la caída del canal arranca AHORA y no se corta sola
        // (solo se corta al destildar o al reiniciar)
        chkFallo.CheckedChanged += (_, _) =>
        {
            if (chkFallo.Checked)
            {
                Parametros.FalloInicioS = sim.T;
                sim.LimpiarFallo();     // empieza una detección nueva
            }
            Parametros.FalloOn = chkFallo.Checked;
        };
    }

    // =========================================================================
    // EL LOOP: se ejecuta cada INTERVALO_MS
    // =========================================================================
    private void Reloj_Tick(object? sender, EventArgs e)
    {
        // 1) Avanzar la simulación: 50 pasos de 1 ms por cada cuadro
        if (!Parametros.Pausa)
        {
            for (int i = 0; i < Config.PASOS_POR_FRAME; i++)
                sim.Step();
        }

        // Cuando pasa la duración del pulso, la casilla se destilda sola
        // (así se puede volver a tildar para repetir la perturbación)
        if (Parametros.PertOn && sim.T >= Parametros.PertInicioS + Parametros.PertDuracionS)
            chkPert.Checked = false;

        if (sim.HT.Count == 0)
            return;

        // 2) Copiar el historial a arreglos (ScottPlot dibuja arreglos)
        double[] t = sim.HT.ToArray();
        double[] qd = sim.HQd.ToArray();
        double[] dp = sim.HDp.ToArray();
        double[] q = sim.HQ.ToArray();
        double[] err = sim.HErr.ToArray();
        double[] pI = sim.HProbI.ToArray();
        double[] pP = sim.HProbP.ToArray();
        double[] dPert = sim.HPert.ToArray();
        double[] qreal = sim.HQreal.ToArray();
        double[] qdProm = sim.HQdProm.ToArray();
        double bufPkts = Parametros.BufferMs / 1000.0 * Parametros.MsrMbps * 1e6 / 8.0 / Config.MSS;

        // Ventana de tiempo visible: los últimos 20 s
        double x1 = Math.Max(sim.T, Config.VENTANA_S);
        double x0 = x1 - Config.VENTANA_S;

        // 3) Redibujar los cuatro gráficos
        // Banda admisible (5–20 ms) y porcentaje del tiempo que el retardo estuvo adentro
        // (los porcentajes se muestran en el panel, debajo de "Factor", para no tapar la curva)
        string textoBanda = $"Banda {Parametros.BandaInfMs:0.#}–{Parametros.BandaSupMs:0.#} ms";
        ActualizarBanda();
        // Curva principal: el retardo estimado PROMEDIADO en la ventana (es la que se compara con la banda).
        // Con BandaVentanaMs = 0 no se promedia y es el retardo estimado de siempre.
        string textoRetardo = Parametros.BandaVentanaMs > 0
        // promedio {Parametros.BandaVentanaMs:0} ms
            ? $"Retardo de cola (estimado)"
            : "Retardo de cola (estimado)";
        // El retardo real (negro, debajo) solo se dibuja cuando se separa del estimado, es decir, cuando la
        // perturbación o el fallo hacen que el sensor no vea el retardo verdadero. Sin perturbación coinciden.
        bool hayDiferencia = false;
        for (int i = 0; i < qreal.Length; i++)
            if (Math.Abs(qreal[i] - qd[i]) > 1.0) { hayDiferencia = true; break; }
        (double[] y, ScottPlot.Color color, string texto)? curvaReal = null;
        if (hayDiferencia)
            curvaReal = (qreal, ScottPlot.Colors.Black, "Retardo de cola (real)");
        double maxRetardo = hayDiferencia ? Math.Max(qdProm.Max(), qreal.Max()) : qdProm.Max();

        Dibujar(gRetardo, t, qdProm, ScottPlot.Colors.Blue, "Retardo [ms]", x0, x1,
                ymax: Math.Max(Math.Max(2 * Parametros.TargetMs, 1.2 * Parametros.BandaSupMs), maxRetardo * 1.1),
                lineaH: Parametros.TargetMs, colorH: ScottPlot.Colors.Red, leyenda: true,
                banda: (Parametros.BandaInfMs, Parametros.BandaSupMs, textoBanda),
                textoCurva: textoRetardo,
                curvaAtras: curvaReal);

        // Señal de error: puede ser negativa, así que el eje Y va de -lim a +lim.
        // Arriba del 0 = retardo de más (el jefe sube la prob.); abajo = de menos (la baja).
        double limErr = Math.Max(Parametros.TargetMs, Math.Max(err.Max(), -err.Min()) * 1.1);
        Dibujar(gError, t, err, ScottPlot.Colors.Purple, "Error [ms]", x0, x1,
                ymax: limErr, ymin: -limErr,
                lineaH: 0, colorH: ScottPlot.Colors.Black,
                textoCurva: "Error e = retardo − target", textoLinea: "Error cero");

        Dibujar(gProb, t, dp, ScottPlot.Colors.Orange, "Prob. de descarte", x0, x1,
                ymax: Math.Max(0.05, dp.Max() * 1.2),
                xLabel: MostrarCola ? null : "Tiempo [s]");

        // Aportes del PI: pueden ser negativos (un término "resta" probabilidad), por eso la línea en 0
        Dibujar(gKi, t, pI, ScottPlot.Colors.DarkRed, "Prob. integral (Ki)", x0, x1,
                ymax: Math.Max(0.01, pI.Max() * 1.2), ymin: Math.Min(0, pI.Min() * 1.2),
                lineaH: 0, colorH: ScottPlot.Colors.Black);

        Dibujar(gKp, t, pP, ScottPlot.Colors.Teal, "Prob. proporcional (Kp)", x0, x1,
                ymax: Math.Max(0.01, pP.Max() * 1.2), ymin: Math.Min(0, pP.Min() * 1.2),
                lineaH: 0, colorH: ScottPlot.Colors.Black);

        // Perturbación: cuántos ms de retardo agrega la caída del canal (0 fuera del pulso)
        Dibujar(gPert, t, dPert, ScottPlot.Colors.Brown, "Perturbación [ms]", x0, x1,
                ymax: Math.Max(Parametros.TargetMs, dPert.Max() * 1.2),
                xLabel: "Tiempo [s]",
                textoCurva: "Retardo agregado por la caída del canal");

        if (MostrarCola)
            Dibujar(gCola, t, q, ScottPlot.Colors.Green, "Cola [paquetes]", x0, x1,
                    ymax: Math.Max(Math.Max(10, bufPkts * 1.05), q.Max() * 1.1),
                    lineaH: bufPkts, colorH: ScottPlot.Colors.Gray, xLabel: "Tiempo [s]");

        // 4) Actualizar el título
        string estado = Parametros.PieOn ? $"Estado: {sim.Controlador.State}" : "Solo tail drop";
        double quedan = Parametros.PertInicioS + Parametros.PertDuracionS - sim.T;
        string pert = Perturbacion.Activa(sim.T)
            ? $"PERTURBACIÓN ACTIVA (canal = {Parametros.MsrMbps * Parametros.PertFactor:0.#} Mbps, quedan {quedan:0} s)"
            : "Perturbación: apagada";
        string fallo = sim.EnFallo
            ? $"   |   FALLO desde t = {sim.TFallo:F1} s"
            : Perturbacion.FalloActivo(sim.T)
                ? $"   |   Fallo activo (canal = {Parametros.MsrMbps * Parametros.FalloFactor:0.#} Mbps), evaluando…"
                : "";
        titulo.Text = $"t = {sim.T,5:F1} s   |   Throughput (último s): {sim.Throughput1s(),5:F1} Mbps   |   " +
                      $"Descartes: {sim.Proceso.Drops}   |   {estado}   |   {pert}{fallo}";
        titulo.Refresh();   // pintarlo ya (si no, Windows lo posterga mientras los gráficos se redibujan)
    }

    /// <summary>Escribe en el panel el % del tiempo dentro, arriba y abajo de la banda admisible.</summary>
    private void ActualizarBanda()
    {
        // Solo ~3 veces por segundo (cada 10 cuadros de 30 ms): si no, el texto cambia tan rápido que no se lee
        // (el paso de "esperando" a los porcentajes se muestra enseguida)
        bool yaMuestraPorcentajes = lblBanda.Text.Contains('%');
        if (cuadrosBanda++ % 10 != 0 && sim.MidiendoBanda && yaMuestraPorcentajes)
            return;
        string banda = $"Banda {Parametros.BandaInfMs:0.#}–{Parametros.BandaSupMs:0.#} ms (desde {Parametros.BandaInicioS:0.#} s)" +
                       (Parametros.BandaVentanaMs > 0 ? $"\nsobre el retardo promediado en {Parametros.BandaVentanaMs / 1000:0.#} s" : "");
        string texto = sim.MidiendoBanda
            ? $"{banda}\n" +
              $"Dentro: {sim.PorcentajeBanda:0.0} %\n" +
              $"Arriba de {Parametros.BandaSupMs:0.#} ms: {sim.PorcentajeArriba:0.0} %\n" +
              $"Abajo de {Parametros.BandaInfMs:0.#} ms: {sim.PorcentajeAbajo:0.0} %\n" +
              $"Retardo promedio: {sim.RetardoPromedioMs:0.0} ms"
            : $"{banda}\nesperando estabilización…";
        if (texto == lblBanda.Text)
            return;                  // no cambió: no se toca (así no se repinta de más)
        lblBanda.Text = texto;
        lblBanda.Refresh();          // pintarlo ya (igual que el título)
    }

    /// <summary>Dibuja una curva en un gráfico, con una línea horizontal opcional (referencia o buffer).</summary>
    private void Dibujar(FormsPlot g, double[] x, double[] y, ScottPlot.Color color, string yLabel,
                                double x0, double x1, double ymax,
                                double? lineaH = null, ScottPlot.Color? colorH = null,
                                bool leyenda = false, string? xLabel = null, double ymin = 0,
                                string? textoCurva = null, string? textoLinea = null,
                                (double inf, double sup, string texto)? banda = null,
                                (double[] y, ScottPlot.Color color, string texto)? curvaAtras = null)
    {
        if (textoCurva != null)
            leyenda = true;
        textoCurva ??= "Retardo de cola (estimado)";
        textoLinea ??= "Referencia (target)";
        var plot = g.Plot;
        plot.Clear();   // se borra y se vuelve a dibujar en cada cuadro

        // Curva opcional que se dibuja primero, para que quede por detrás de la principal
        if (curvaAtras.HasValue)
        {
            var atras = plot.Add.Scatter(x, curvaAtras.Value.y);
            atras.Color = curvaAtras.Value.color;
            atras.LineWidth = 1.5f;
            atras.MarkerSize = 0;
            atras.LegendText = curvaAtras.Value.texto;
        }

        var curva = plot.Add.Scatter(x, y);
        curva.Color = color;
        curva.LineWidth = 1.5f;
        curva.MarkerSize = 0;
        if (leyenda)
            curva.LegendText = textoCurva;

        if (lineaH.HasValue)
        {
            var h = plot.Add.HorizontalLine(lineaH.Value);
            h.Color = colorH ?? ScottPlot.Colors.Gray;
            h.LineWidth = 1.5f;
            h.LinePattern = leyenda ? ScottPlot.LinePattern.Dashed : ScottPlot.LinePattern.Dotted;
            if (leyenda)
            {
                curva.LegendText = textoCurva;
                h.LegendText = textoLinea;
            }
        }

        // Banda admisible: dos líneas horizontales (límite inferior y superior)
        if (banda.HasValue)
        {
            var inf = plot.Add.HorizontalLine(banda.Value.inf);
            var sup = plot.Add.HorizontalLine(banda.Value.sup);
            foreach (var l in new[] { inf, sup })
            {
                l.Color = ScottPlot.Colors.Green;
                l.LineWidth = 1.5f;
                l.LinePattern = ScottPlot.LinePattern.Dotted;
            }
            sup.LegendText = banda.Value.texto;   // una sola entrada en la leyenda
        }

        // Fallo: línea VERTICAL roja, gruesa y continua en el instante en que el sistema entró en fallo.
        // (La referencia/target es horizontal y punteada: así no se confunden.)
        if (sim.TFallo.HasValue && sim.TFallo.Value >= x0 && sim.TFallo.Value <= x1)
        {
            var vf = plot.Add.VerticalLine(sim.TFallo.Value);
            vf.Color = ScottPlot.Colors.Red;
            vf.LineWidth = 3f;
            vf.LinePattern = ScottPlot.LinePattern.Solid;
            if (leyenda)
                vf.LegendText = "FALLO";
        }

        if (leyenda)
            plot.ShowLegend(ScottPlot.Alignment.UpperRight);

        plot.YLabel(yLabel);
        if (xLabel != null)
            plot.XLabel(xLabel);

        plot.Axes.SetLimits(x0, x1, ymin, ymax);
        g.Refresh();
    }
}
