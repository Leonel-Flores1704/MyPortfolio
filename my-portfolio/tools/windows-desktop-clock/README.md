# Reloj de escritorio para Windows

Aplicación de escritorio con un reloj personalizable y un panel de recursos que aparece al pasar el cursor. En el reloj, el clic izquierdo abre **Personalizar** y arrastrar desde el centro lo mueve. Los tiradores laterales ajustan el ancho, el inferior ajusta la altura y las esquinas cambian ambas dimensiones.

## Compilación

Desde la carpeta del portafolio, ejecuta el script en PowerShell de Windows. Usa el compilador de .NET Framework 4.8 o posterior y las bibliotecas de WPF del sistema.

```powershell
.\tools\windows-desktop-clock\CompilarReloj.ps1
```

El ejecutable queda en `tools/windows-desktop-clock/dist/Reloj de escritorio.exe`. La compilación no requiere npm ni NuGet. Para abrir la copia compilada, cierra primero cualquier instancia del reloj desde su menú contextual.

## Arquitectura

| Archivo | Responsabilidad |
| --- | --- |
| `RelojEscritorio.cs` | Punto de entrada con un mutex de instancia única. Crea la ventana WPF transparente y usa Win32 para colocarla detrás de las aplicaciones. Gestiona el movimiento y los tiradores. |
| `HoraReloj.cs` | Dibuja los números con WPF y aplica fuente, color, grosor y proporciones. El estilo Flip anima solo las tarjetas cuyos números cambian. |
| `EstadoSistema.cs` | Lee batería, memoria y tiempos de CPU mediante Win32. Usa .NET para consultar disco, red y procesos. Calcula CPU y tráfico a partir de la diferencia entre lecturas consecutivas. |
| `PanelSistema.cs` | Abre el panel al pasar el cursor y actualiza los datos aproximadamente cada segundo en segundo plano. La vista expandida consulta disco, red y las aplicaciones con más CPU o RAM. |
| `PersonalizarReloj.cs` y `.xaml` | Controles de apariencia, tipografía y panel. Los cambios se aplican al reloj mientras se editan. La búsqueda filtra la lista local de fuentes y el cursor cambia temporalmente la fuente renderizada hasta elegir una. |
| `SelectorColor.cs` y `.xaml` | Espectro HSV, paleta, código hexadecimal y favoritos compartidos entre el reloj y el panel. |
| `CuentagotasPantalla.cs` | Cubre la pantalla durante la selección y lee el píxel señalado con las API de Windows. |
| `AparienciaReloj.cs` | Modelos de la apariencia del reloj y del panel. Valida y guarda ambos en el registro del usuario. |

La aplicación usa **C#** para la lógica y **XAML** para la interfaz de personalización y el selector. El compilador integra los dos archivos XAML como recursos del ejecutable, y WPF los carga al abrir esas ventanas.

Las preferencias, la posición y los favoritos se guardan en `HKEY_CURRENT_USER\Software\Codex\RelojEscritorio`. Las métricas se leen en el equipo y se muestran en el panel en memoria.
