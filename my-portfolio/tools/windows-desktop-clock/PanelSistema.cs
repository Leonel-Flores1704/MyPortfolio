using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

internal sealed class PanelSistema
{
    internal const double Ancho = 420;
    private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-MX");
    private readonly SolidColorBrush Alerta = new SolidColorBrush();
    private readonly SolidColorBrush FondoPanel = new SolidColorBrush();
    private readonly SolidColorBrush FondoTarjeta = new SolidColorBrush();
    private readonly SolidColorBrush FondoBoton = new SolidColorBrush();
    private readonly SolidColorBrush Contorno = new SolidColorBrush();
    private readonly SolidColorBrush Marco = new SolidColorBrush();
    private readonly SolidColorBrush Texto = new SolidColorBrush();
    private readonly SolidColorBrush Secundario = new SolidColorBrush();
    private readonly SolidColorBrush Suave = new SolidColorBrush();
    private readonly SolidColorBrush Acento = new SolidColorBrush();
    private readonly SolidColorBrush BarraActiva = new SolidColorBrush();
    private static readonly ControlTemplate PlantillaBoton = (ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                          xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Button"">
            <Border x:Name=""Fondo"" Background=""{TemplateBinding Background}""
                    BorderBrush=""{TemplateBinding BorderBrush}""
                    BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""9""
                    Padding=""{TemplateBinding Padding}"">
                <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
            </Border>
            <ControlTemplate.Triggers>
                <Trigger Property=""IsMouseOver"" Value=""True"">
                    <Setter TargetName=""Fondo"" Property=""BorderBrush""
                            Value=""{Binding Foreground, RelativeSource={RelativeSource TemplatedParent}}""/>
                </Trigger>
                <Trigger Property=""IsPressed"" Value=""True"">
                    <Setter TargetName=""Fondo"" Property=""Opacity"" Value="".75""/>
                </Trigger>
                <Trigger Property=""IsKeyboardFocused"" Value=""True"">
                    <Setter TargetName=""Fondo"" Property=""BorderBrush""
                            Value=""{Binding Foreground, RelativeSource={RelativeSource TemplatedParent}}""/>
                </Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>");
    private static readonly ControlTemplate PlantillaBarra = (ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                          xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""ProgressBar"">
            <Grid>
                <Border x:Name=""PART_Track"" Background=""{TemplateBinding Background}"" CornerRadius=""3""/>
                <Border x:Name=""PART_Indicator"" Background=""{TemplateBinding Foreground}""
                        CornerRadius=""3"" HorizontalAlignment=""Left""/>
            </Grid>
        </ControlTemplate>");
    private readonly Border reloj;
    private readonly Border tarjeta;
    private readonly Popup popup;
    private readonly DispatcherTimer espera;
    private readonly DispatcherTimer actualizacion;
    private readonly Stopwatch fuera = new Stopwatch();
    private readonly TarjetaIndicador bateria, ram, cpu;
    private readonly TextBlock disco, red, velocidades;
    private readonly TextBlock[] nombres = new TextBlock[3];
    private readonly TextBlock[] valores = new TextBlock[3];
    private readonly StackPanel detalles;
    private readonly Button expandir, ordenar;
    private EstadoSistema origen;
    private EstadoSistema.Lectura ultima;
    private bool leyendo;
    private bool ordenarCpu = true;
    private bool vistaPrevia;
    internal bool Suspendido { get; set; }

    internal PanelSistema(Border reloj)
    {
        this.reloj = reloj;
        var contenido = new StackPanel { UseLayoutRounding = true };
        var encabezado = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        expandir = Boton("Ver más  ⌄", "Ver más detalles del sistema");
        DockPanel.SetDock(expandir, Dock.Right);
        encabezado.Children.Add(expandir);
        encabezado.Children.Add(Etiqueta("Sistema", 26, Texto, true));
        contenido.Children.Add(encabezado);

        var indicadores = new Grid();
        for (int columna = 0; columna < 3; columna++)
        {
            if (columna > 0) indicadores.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            indicadores.ColumnDefinitions.Add(new ColumnDefinition());
        }
        bateria = new TarjetaIndicador(this, indicadores, 0, "Batería", "Nivel de batería");
        ram = new TarjetaIndicador(this, indicadores, 2, "RAM", "Proporción de RAM en uso");
        cpu = new TarjetaIndicador(this, indicadores, 4, "CPU", "Porcentaje de CPU en uso");
        contenido.Children.Add(indicadores);

        detalles = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 18, 0, 0) };
        contenido.Children.Add(detalles);

        var infraestructura = new StackPanel();
        var bloqueInfraestructura = Superficie(infraestructura, new Thickness(13, 9, 13, 9));
        bloqueInfraestructura.Margin = new Thickness(0, 0, 0, 18);
        detalles.Children.Add(bloqueInfraestructura);
        disco = Etiqueta("—", 15, Acento, true);
        infraestructura.Children.Add(Fila("Disco", disco));
        infraestructura.Children.Add(Divisor(7));
        var datosRed = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        red = Etiqueta("—", 15, Acento, true);
        red.TextAlignment = TextAlignment.Right;
        datosRed.Children.Add(red);
        velocidades = Etiqueta("↓ —     ↑ —", 13, Suave);
        velocidades.TextAlignment = TextAlignment.Right;
        velocidades.Margin = new Thickness(0, 3, 0, 0);
        datosRed.Children.Add(velocidades);
        infraestructura.Children.Add(Fila("Red", datosRed));

        var encabezadoApps = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        ordenar = Boton("CPU  ⇄", "Apps por CPU. Cambiar a RAM");
        DockPanel.SetDock(ordenar, Dock.Right);
        encabezadoApps.Children.Add(ordenar);
        encabezadoApps.Children.Add(Etiqueta("Apps con mayor uso", 16, Texto, true));
        detalles.Children.Add(encabezadoApps);
        for (int indice = 0; indice < nombres.Length; indice++)
        {
            if (indice > 0) detalles.Children.Add(Divisor(0));
            valores[indice] = Etiqueta("—", 15, Acento, true);
            nombres[indice] = Etiqueta("—", 14, Secundario);
            detalles.Children.Add(Fila(nombres[indice], valores[indice]));
        }

        tarjeta = new Border {
            Width = Ancho,
            Background = FondoPanel,
            BorderBrush = Marco,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(19),
            Padding = new Thickness(17, 14, 17, 12),
            Child = contenido
        };
        AutomationProperties.SetName(tarjeta, "Estado del sistema");
        popup = new Popup {
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            PlacementTarget = reloj,
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = (panel, ancla, desplazamiento) => {
                double izquierda = (ancla.Width - panel.Width) / 2;
                return new[] {
                    new CustomPopupPlacement(new Point(izquierda, ancla.Height + 5), PopupPrimaryAxis.Horizontal),
                    new CustomPopupPlacement(new Point(izquierda, -panel.Height - 5), PopupPrimaryAxis.Horizontal)
                };
            },
            StaysOpen = true,
            Child = tarjeta
        };

        espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        espera.Tick += (sender, args) => VigilarCursor();
        actualizacion = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        actualizacion.Tick += (sender, args) => Actualizar();
        reloj.MouseEnter += (sender, args) => Abrir();
        expandir.Click += (sender, args) => Expandir();
        ordenar.Click += (sender, args) => {
            ordenarCpu = !ordenarCpu;
            ordenar.Content = ordenarCpu ? "CPU  ⇄" : "RAM  ⇄";
            AutomationProperties.SetName(ordenar,
                ordenarCpu ? "Apps por CPU. Cambiar a RAM" : "Apps por RAM. Cambiar a CPU");
            MostrarApps();
        };
    }

    internal void Aplicar(AparienciaPanel apariencia)
    {
        byte alpha = (byte)Math.Round(255 * apariencia.Opacidad / 100.0);
        // Keep the popup hit-testable at zero opacity so the pointer can cross it.
        FondoPanel.Color = ConAlpha(apariencia.Fondo, Math.Max((byte)1, alpha));
        FondoTarjeta.Color = ConAlpha(apariencia.Tarjetas, alpha);
        Texto.Color = apariencia.Texto;
        Secundario.Color = Mezclar(apariencia.Fondo, apariencia.Texto, .77);
        Suave.Color = Mezclar(apariencia.Fondo, apariencia.Texto, .67);
        Acento.Color = apariencia.Acento;
        Color tarjetas = apariencia.Tarjetas;
        double luminosidad = .2126 * tarjetas.R + .7152 * tarjetas.G + .0722 * tarjetas.B;
        Alerta.Color = luminosidad >= 155 ? Color.FromRgb(147, 64, 13) : Color.FromRgb(255, 191, 141);
        BarraActiva.Color = Mezclar(apariencia.Acento, apariencia.Tarjetas, .13);
        Contorno.Color = Mezclar(apariencia.Tarjetas, apariencia.Texto, .14);
        Marco.Color = ConAlpha(Mezclar(apariencia.Tarjetas, apariencia.Acento, .5), 156);
        FondoBoton.Color = Mezclar(apariencia.Tarjetas, apariencia.Acento, .11);
    }

    internal void MostrarVistaPrevia(bool activa)
    {
        if (activa == vistaPrevia) return;
        if (activa)
            Abrir(true);
        else
            Cerrar();
    }

    private void Abrir(bool previa = false)
    {
        if ((!previa && Suspendido) || reloj.IsMouseCaptured) return;
        vistaPrevia = previa;
        if (previa)
        {
            detalles.Visibility = Visibility.Visible;
            CambiarTextoExpansion(true);
        }
        if (popup.IsOpen)
        {
            Actualizar();
            return;
        }
        origen = new EstadoSistema();
        ultima = null;
        Mostrar();
        popup.IsOpen = true;
        espera.Start();
        actualizacion.Start();
        Actualizar();
    }

    internal void Cerrar()
    {
        espera.Stop();
        actualizacion.Stop();
        fuera.Reset();
        popup.IsOpen = false;
        origen = null;
        ultima = null;
        vistaPrevia = false;
        detalles.Visibility = Visibility.Collapsed;
        CambiarTextoExpansion(false);
    }

    private void VigilarCursor()
    {
        if (vistaPrevia) return;
        if (reloj.IsMouseCaptured || !reloj.IsVisible)
        {
            Cerrar();
            return;
        }
        if (reloj.IsMouseOver || tarjeta.IsMouseOver)
        {
            fuera.Reset();
            return;
        }
        fuera.Start();
        if (fuera.ElapsedMilliseconds >= 320) Cerrar();
    }

    private void Expandir()
    {
        bool expandido = detalles.Visibility != Visibility.Visible;
        detalles.Visibility = expandido ? Visibility.Visible : Visibility.Collapsed;
        CambiarTextoExpansion(expandido);
        if (expandido) Actualizar();
    }

    private void CambiarTextoExpansion(bool expandido)
    {
        expandir.Content = expandido ? "Ver menos  ⌃" : "Ver más  ⌄";
        AutomationProperties.SetName(expandir,
            expandido ? "Contraer detalles del sistema" : "Ver más detalles del sistema");
    }

    private async void Actualizar()
    {
        var fuente = origen;
        if (fuente == null || leyendo) return;
        bool expandido = detalles.Visibility == Visibility.Visible;
        leyendo = true;
        try
        {
            var lectura = await Task.Run(() => fuente.Leer(expandido));
            if (fuente == origen)
            {
                ultima = lectura;
                Mostrar();
            }
        }
        catch (System.ComponentModel.Win32Exception) { }
        catch (InvalidOperationException) { }
        finally
        {
            leyendo = false;
        }
    }

    private void Mostrar()
    {
        MostrarIndicadores();
        disco.Text = "—";
        disco.Foreground = Acento;
        red.Text = "—";
        velocidades.Text = "↓ —     ↑ —";
        if (ultima != null)
        {
            if (ultima.DiscoTotal > 0)
            {
                disco.Text = string.Format(Espanol, "{0}  ·  {1:0.#} de {2:0.#} GB libres",
                    ultima.Unidad, Gb(ultima.DiscoLibre), Gb(ultima.DiscoTotal));
                if ((double)ultima.DiscoLibre / ultima.DiscoTotal < 0.10)
                    disco.Foreground = Alerta;
            }
            red.Text = ultima.Red ?? "—";
            velocidades.Text = "↓ " + Velocidad(ultima.Descarga) + "     ↑ " + Velocidad(ultima.Subida);
        }
        MostrarApps();
    }

    private void MostrarIndicadores()
    {
        int? nivel = ultima == null ? null : ultima.Bateria;
        bateria.Actualizar(nivel.HasValue ? Porcentaje(nivel.Value) : "—", EstadoBateria(),
            nivel.GetValueOrDefault(), nivel.HasValue && nivel.Value <= 20 && !ultima.Conectada);

        if (ultima != null && ultima.RamTotal > 0)
        {
            double proporcion = 100.0 * ultima.RamUsada / ultima.RamTotal;
            ram.Actualizar(Gb(ultima.RamUsada).ToString("0.#", Espanol),
                string.Format(Espanol, "de {0:0.#} GB", Gb(ultima.RamTotal)), proporcion);
        }
        else
        {
            ram.Actualizar("—", "", 0);
        }

        int? carga = ultima == null ? null : ultima.Cpu;
        cpu.Actualizar(carga.HasValue ? Porcentaje(carga.Value) : "—", "", carga.GetValueOrDefault());
    }

    private string EstadoBateria()
    {
        if (ultima == null) return "";
        if (ultima.Conectada) return "Enchufada";
        if (!ultima.SegundosBateria.HasValue) return ultima.Bateria.HasValue ? "En batería" : "";
        var restante = TimeSpan.FromSeconds(ultima.SegundosBateria.Value);
        int horas = (int)restante.TotalHours;
        return horas > 0 ? string.Format(Espanol, "{0} h {1} min", horas, restante.Minutes)
            : string.Format(Espanol, "{0} min", Math.Max(1, restante.Minutes));
    }

    private void MostrarApps()
    {
        var apps = ultima == null || (ordenarCpu && !ultima.CpuAppsDisponible)
            ? new EstadoSistema.Aplicacion[0] : (ordenarCpu
            ? ultima.Aplicaciones.OrderByDescending(app => app.Cpu).ThenByDescending(app => app.Memoria)
            : ultima.Aplicaciones.OrderByDescending(app => app.Memoria)).Take(nombres.Length).ToArray();
        for (int indice = 0; indice < nombres.Length; indice++)
        {
            bool disponible = indice < apps.Length;
            nombres[indice].Text = disponible ? apps[indice].Nombre : "—";
            valores[indice].Text = disponible
                ? (ordenarCpu ? Porcentaje(apps[indice].Cpu) : string.Format(Espanol, "{0:0} MB", apps[indice].Memoria / 1048576.0))
                : "—";
        }
    }

    private static double Gb(double bytes) { return bytes / 1073741824.0; }

    private static string Porcentaje(double porcentaje)
    {
        return porcentaje.ToString("0.#", Espanol) + " %";
    }

    private static string Velocidad(double? bytes)
    {
        if (!bytes.HasValue) return "—";
        double kilobytes = bytes.Value / 1024;
        return kilobytes >= 1024 ? string.Format(Espanol, "{0:0.#} MB/s", kilobytes / 1024)
            : string.Format(Espanol, "{0:0.#} KB/s", kilobytes);
    }

    private DockPanel Fila(string titulo, FrameworkElement valor)
    {
        return Fila(Etiqueta(titulo, 14, Secundario), valor);
    }

    private static DockPanel Fila(TextBlock nombre, FrameworkElement valor)
    {
        var fila = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        DockPanel.SetDock(valor, Dock.Right);
        fila.Children.Add(valor);
        nombre.Margin = new Thickness(0, 0, 8, 0);
        nombre.TextTrimming = TextTrimming.CharacterEllipsis;
        fila.Children.Add(nombre);
        return fila;
    }

    private Border Divisor(double margen)
    {
        return new Border { Height = 1, Background = Contorno, Margin = new Thickness(0, margen, 0, margen) };
    }

    private Border Superficie(UIElement contenido, Thickness margenInterior)
    {
        return new Border {
            Background = FondoTarjeta, BorderBrush = Contorno, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13), Padding = margenInterior, Child = contenido
        };
    }

    private Button Boton(string texto, string nombre)
    {
        var boton = new Button {
            Content = texto, FontSize = 14, Foreground = Acento, Background = FondoBoton,
            BorderBrush = Contorno, BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 5, 11, 5), Cursor = System.Windows.Input.Cursors.Hand,
            Template = PlantillaBoton
        };
        AutomationProperties.SetName(boton, nombre);
        return boton;
    }

    private static TextBlock Etiqueta(string texto, double tamano, Brush color, bool negrita = false)
    {
        return new TextBlock {
            Text = texto, FontFamily = new FontFamily("Segoe UI"), FontSize = tamano,
            Foreground = color, FontWeight = negrita ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Color ConAlpha(Color color, byte alpha)
    {
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    private static Color Mezclar(Color baseColor, Color tono, double proporcion)
    {
        return Color.FromRgb((byte)Math.Round(baseColor.R + (tono.R - baseColor.R) * proporcion),
            (byte)Math.Round(baseColor.G + (tono.G - baseColor.G) * proporcion),
            (byte)Math.Round(baseColor.B + (tono.B - baseColor.B) * proporcion));
    }

    private sealed class TarjetaIndicador
    {
        private readonly PanelSistema panel;
        private readonly TextBlock numero, nota;
        private readonly ProgressBar barra;

        internal TarjetaIndicador(PanelSistema panel, Grid contenedor, int columna, string titulo, string nombreBarra)
        {
            this.panel = panel;
            var contenido = new StackPanel();
            contenido.Children.Add(Etiqueta(titulo, 13, panel.Secundario));
            numero = Etiqueta("—", 24, panel.Texto, true);
            numero.Margin = new Thickness(0, 5, 0, 0);
            contenido.Children.Add(numero);
            nota = Etiqueta("", 12, panel.Suave);
            nota.MinHeight = 17;
            nota.TextTrimming = TextTrimming.CharacterEllipsis;
            contenido.Children.Add(nota);
            barra = new ProgressBar {
                Maximum = 100, Height = 5, Margin = new Thickness(0, 8, 0, 0),
                Foreground = panel.BarraActiva, Background = panel.Contorno, Template = PlantillaBarra
            };
            AutomationProperties.SetName(barra, nombreBarra);
            contenido.Children.Add(barra);
            var superficie = panel.Superficie(contenido, new Thickness(12, 10, 12, 11));
            Grid.SetColumn(superficie, columna);
            contenedor.Children.Add(superficie);
        }

        internal void Actualizar(string lectura, string estado, double porcentaje, bool alerta = false)
        {
            numero.Text = lectura;
            numero.Foreground = alerta ? panel.Alerta : panel.Texto;
            nota.Text = estado;
            barra.Value = porcentaje;
            barra.Foreground = alerta ? panel.Alerta : panel.BarraActiva;
        }
    }
}
