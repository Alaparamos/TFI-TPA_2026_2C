# Simulación de Controlador PI para AQM: DOCSIS-PIE (RFC 8034)

**Trabajo Práctico Integrador — Técnicas para la Automatización — UTN FRBA**

- **Alumnos:** Ariel Miranda y Alejandro Lapa Ramos
- **Curso:** K4521
- **Docente:** Prof. Civale

---

## Descripción del Sistema

Un cable módem (DOCSIS) tiene una **cola de subida**: los paquetes que mandan los usuarios esperan ahí hasta que el canal los despacha. Si la cola se llena demasiado, aparece el *bufferbloat*: el retardo crece a cientos de milisegundos y las aplicaciones interactivas (videollamadas, juegos) se vuelven inusables.

**DOCSIS-PIE** (*Proportional Integral controller Enhanced*, RFC 8034) es un mecanismo de gestión activa de colas (AQM) que mantiene el **retardo de cola** cerca de un valor de referencia **descartando paquetes en forma aleatoria antes de que la cola se llene**. Los emisores TCP interpretan cada descarte como congestión y reducen su velocidad.

Este trabajo modela DOCSIS-PIE como un sistema de control de **lazo cerrado** y lo simula con una aplicación gráfica interactiva.

### Diagrama de bloques

![Diagrama de bloques del lazo DOCSIS-PIE](docs/diagrama_bloques.png)

- El **controlador DOCSIS-PIE** calcula el error e[k] = qdelay[k] − qref y lo procesa con una rama **proporcional**, Kp·(e[k] − e[k−1]), y una **integral**, Ki·e[k] (en el diagrama figuran como β y α, los nombres del RFC). Los **ajustes PIE** acumulan el resultado en `drop_prob`.
- El **actuador** admite o descarta cada paquete según `drop_prob`.
- La **perturbación d(t)** se suma al tráfico admitido a la entrada del proceso. La caída del canal equivale a un d(t) positivo: sale menos de lo que entra, y la cola crece igual que si entrara de más.
- El **proceso**, representado por un solo proceso de flujo ascendente, produce el retardo efectivo qreal, que sufren las aplicaciones (**carga**). Las aplicaciones (TCP) ajustan el tráfico que generan.
- El **elemento de medición** no mide qreal. **Estima** el retardo con f(Q, T, P, R), a partir de la cola Q y de la información interna del **doble token bucket** (tokens T, Peak Rate P y tasa R). Esa estimación, qdelay[k], es la realimentación.

---

## Requisitos

- **Windows** (la aplicación gráfica usa Windows Forms).
- **Visual Studio 2022 Community** (recomendado, gratuito) con la carga de trabajo **"Desarrollo de escritorio de .NET"**: permite abrir `DocsisPie.sln` y ejecutar con **F5**. Se descarga de https://visualstudio.microsoft.com/es/vs/community/
- **.NET 7 SDK**: incluye todo lo necesario para compilar y ejecutar el proyecto, incluido el runtime de escritorio. Se descarga de https://dotnet.microsoft.com/download/dotnet/7.0 (columna **SDK**, versión x64).
- Descargar la librería de gráficos **ScottPlot** desde NuGet.

---

## Ejecución rápida

1. Descargar el archivo comprimido **TFI_Ramos_Miranda_version_final_20261220.zip** desde el siguiente link: https://github.com/Alaparamos/TFI-TPA_2026_2C/releases/download/v2.0/TFI_Ramos_Miranda_version_final_20261220.zip
2. Descomprimirlo.
3. Ejecutar **DocsisPie.App.exe**.

---

## Estructura del Proyecto

```
DocsisPie.sln
├── docs/
│   └── diagrama_bloques.png Diagrama de bloques del lazo
├── DocsisPie.Core/          Lógica del lazo (biblioteca)
│   ├── Config.cs            Constantes de la simulación y del RFC (A.1.2)
│   ├── Parametros.cs        Parámetros ajustables desde el panel (A.1.1)
│   ├── EstadoAqm.cs         Estados: INACTIVE, QUIESCENT, ACTIVE
│   ├── Flow.cs              Un emisor TCP (ventana, umbral, reacción a pérdidas)
│   ├── Proceso.cs           Proceso: cola, shaper DOCSIS y emisores TCP
│   ├── Perturbacion.cs      Pulso de caída del canal
│   ├── Sensor.cs            Estimación del retardo de cola
│   ├── Controlador.cs       PI + auto-tuning + máquina de estados (A.2)
│   ├── Actuador.cs          Descarte aleatorio de paquetes (A.3)
│   └── Sim.cs               Lazo cerrado: conecta todo y guarda el historial
└── DocsisPie.App/           Interfaz gráfica (WinForms + ScottPlot)
    ├── Program.cs
    └── Monitor.cs           Gráficos, sliders y botones
```

---

## Uso de la Simulación Interactiva

### Controles

| Controlador | Proceso | Perturbación |
|---|---|---|
| Target [ms] (1–50) | MSR [Mbps] (1–50) | Duración [s] (1–60) |
| INTERVAL [ms] (5–50) | Peak Rate [Mbps] (1–100) | Factor ×MSR (0,05–1) |
| A (alpha) – Ki (0–1,5) | Max Burst [KB] (10–5000) | Casilla **Perturbación** |
| B (beta) – Kp (0–6) | Flujos TCP (1–50) | |
| MAX_BURST [ms] (0–300) | RTT base [ms] (10–200) | |
| Buffer [ms @MSR] (20–1000) | | |

Botones: **Reiniciar** (vuelve a t = 0) y **Pausa / Reanudar**.

El título muestra el tiempo simulado, el throughput del último segundo, los descartes totales, el estado del AQM y el estado de la perturbación.

### Gráficos

| Columna izquierda | Columna derecha |
|---|---|
| **1. Respuesta:** retardo de cola (salida) y referencia (target) | **4. Aporte integral (Ki)** a la probabilidad de descarte |
| **2. Error:** e(t) = retardo − target | **5. Aporte proporcional (Kp)** a la probabilidad de descarte |
| **3. Señal de control:** probabilidad de descarte p | **6. Perturbación:** retardo agregado por la caída del canal [ms] |
