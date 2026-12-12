using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;
using PixelRect = System.Drawing.Rectangle;

internal sealed class DesktopClock : Window
{
    private const string SettingsKey = AparienciaReloj.ClaveRegistro;
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "CodexRelojEscritorio";
    private const double BaseWidth = 282;
    private static readonly Geometry MarcaEsquina = Geometry.Parse("M 0,8 L 8,0 M 4,8 L 8,4");
    private static readonly Geometry MarcaInferior = Geometry.Parse("M 0,0 L 16,0");
    private static readonly Geometry MarcaLateral = Geometry.Parse("M 0,0 L 0,16");
    private static readonly ControlTemplate PlantillaTirador = (ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" TargetType=""Thumb"">
            <Grid Background=""#01000000"">
                <Path Data=""{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}"" Stroke=""#BE141820"" StrokeThickness=""3.5""
                      HorizontalAlignment=""Center"" VerticalAlignment=""Center""
                      StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round""/>
                <Path Data=""{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}"" Stroke=""#F1F5FA"" StrokeThickness=""1.4""
                      HorizontalAlignment=""Center"" VerticalAlignment=""Center""
                      StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round""/>
            </Grid>
        </ControlTemplate>");
    private readonly HoraReloj timeText;
    private readonly TextBlock dateText;
    private readonly Border body;
    private readonly Grid glass;
    private readonly Thumb esquinaIzquierda, bordeInferior, esquinaDerecha, bordeIzquierdo, bordeDerecho;
    private readonly PanelSistema panelSistema;
    private readonly ContextMenu menuPersonalizar;
    private readonly DispatcherTimer guardarApariencia;
    private readonly DispatcherTimer timer;
    private readonly CultureInfo spanish = CultureInfo.GetCultureInfo("es-MX");
    private AparienciaReloj apariencia = AparienciaReloj.Cargar(SettingsKey);
    private Window personalizacion;
    private PersonalizarReloj editorPersonalizacion;
    private IntPtr clockHandle;
    private DesktopLayer.Pixel dragOffset;
    private Point pressPoint;
    private bool dragging;
    private bool guardarNuevaPosicion;
    private AjusteTamano ajuste;
    private enum BordeAjuste { EsquinaIzquierda, Inferior, EsquinaDerecha, Izquierdo, Derecho }

    private sealed class AjusteTamano
    {
        internal DesktopLayer.Pixel CursorInicial;
        internal Rect Ancla;
        internal Rect Monitor;
        internal int Escala;
        internal int EscalaVertical;
        internal int EscalaHorizontal;
        internal BordeAjuste Borde;
    }

    [STAThread]
    private static void Main()
    {
        bool firstInstance;
        using (var instance = new Mutex(true, @"Local\CodexRelojEscritorio", out firstInstance))
        {
            if (firstInstance)
                new Application().Run(new DesktopClock());
        }
    }

    private DesktopClock()
    {
        Title = "Reloj de escritorio";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = false;

        SourceInitialized += (sender, args) => RestorePosition();
        Loaded += (sender, args) => AttachToDesktop();

        timeText = new HoraReloj();
        AutomationProperties.SetName(timeText, "Hora");
        dateText = new TextBlock {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            TextAlignment = TextAlignment.Center
        };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(timeText);
        stack.Children.Add(dateText);

        body = new Border {
            CornerRadius = new CornerRadius(26),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.SizeAll
        };
        glass = new Grid();
        body.Margin = new Thickness(11, 9, 11, 12);
        glass.Children.Add(body);
        stack.Margin = new Thickness(19, 9, 19, 19);
        stack.IsHitTestVisible = false;
        glass.Children.Add(stack);
        panelSistema = new PanelSistema(body);
        menuPersonalizar = new ContextMenu { PlacementTarget = body, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menuPersonalizar.Items.Add(CreatePersonalizeItem());
        menuPersonalizar.Opened += (sender, args) => panelSistema.Suspendido = true;
        menuPersonalizar.Closed += (sender, args) => panelSistema.Suspendido = personalizacion != null;
        body.MouseLeftButtonDown += (sender, args) => {
            panelSistema.Cerrar();
            StartDrag(args);
        };
        body.MouseMove += (sender, args) => MoveWithPointer(args);
        body.MouseLeftButtonUp += (sender, args) => FinishPress(args);
        body.LostMouseCapture += (sender, args) => {
            if (dragging) SavePosition();
            dragging = false;
        };
        body.ContextMenu = BuildMenu();
        body.ContextMenuOpening += (sender, args) => panelSistema.Cerrar();
        var superficie = new Grid();
        superficie.Children.Add(new Viewbox { Child = glass, Stretch = Stretch.Fill });
        esquinaIzquierda = CrearTirador(BordeAjuste.EsquinaIzquierda);
        bordeInferior = CrearTirador(BordeAjuste.Inferior);
        esquinaDerecha = CrearTirador(BordeAjuste.EsquinaDerecha);
        bordeIzquierdo = CrearTirador(BordeAjuste.Izquierdo);
        bordeDerecho = CrearTirador(BordeAjuste.Derecho);
        superficie.Children.Add(esquinaIzquierda);
        superficie.Children.Add(bordeInferior);
        superficie.Children.Add(esquinaDerecha);
        superficie.Children.Add(bordeIzquierdo);
        superficie.Children.Add(bordeDerecho);
        superficie.MouseEnter += (sender, args) => MostrarTiradores(true);
        superficie.MouseLeave += (sender, args) => MostrarTiradores(false);
        Content = superficie;

        ApplyAppearance();
        Rect area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, area.Right - Width - 17);
        Top = area.Top + 19;
        guardarApariencia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        guardarApariencia.Tick += (sender, args) => SaveAppearance();

        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (sender, args) => {
            UpdateClock();
            DesktopLayer.KeepBehindApps(clockHandle);
        };
        Closed += (sender, args) => {
            timer.Stop();
            panelSistema.Cerrar();
            if (guardarApariencia.IsEnabled) SaveAppearance();
        };
        UpdateClock();
        timer.Start();
    }

    private ContextMenu BuildMenu()
    {
        var startWithWindows = new MenuItem { Header = "Abrir al iniciar Windows", IsCheckable = true };
        using (var startup = Registry.CurrentUser.OpenSubKey(StartupKey))
            startWithWindows.IsChecked = startup != null && startup.GetValue(StartupName) != null;

        startWithWindows.Click += (sender, args) => {
            using (var startup = Registry.CurrentUser.CreateSubKey(StartupKey))
            {
                if (startWithWindows.IsChecked)
                    startup.SetValue(StartupName, "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                else
                    startup.DeleteValue(StartupName, false);
            }
        };
        var close = new MenuItem { Header = "Cerrar reloj" };
        close.Click += (sender, args) => Close();
        var menu = new ContextMenu();
        menu.Items.Add(CreatePersonalizeItem());
        menu.Items.Add(new Separator());
        menu.Items.Add(startWithWindows);
        menu.Items.Add(new Separator());
        menu.Items.Add(close);
        return menu;
    }

    private MenuItem CreatePersonalizeItem()
    {
        var item = new MenuItem { Header = "Personalizar" };
        item.Click += (sender, args) => OpenPersonalization();
        return item;
    }

    private void OpenPersonalization()
    {
        if (personalizacion != null)
        {
            personalizacion.Activate();
            return;
        }

        panelSistema.Cerrar();
        panelSistema.Suspendido = true;
        editorPersonalizacion = new PersonalizarReloj(apariencia, nueva => {
            apariencia = nueva;
            double ancho = Width, alto = Height;
            ApplyAppearance();
            if (ancho != Width || alto != Height)
            {
                Rect espacio = MonitorWorkArea();
                Left = Math.Max(espacio.Left, Math.Min(Left, espacio.Right - Width));
                Top = Math.Max(espacio.Top, Math.Min(Top, espacio.Bottom - Height));
                guardarNuevaPosicion = true;
            }
            guardarApariencia.Stop();
            guardarApariencia.Start();
        }, panelSistema.MostrarVistaPrevia, fuente => timeText.Aplicar(apariencia, fuente));
        personalizacion = editorPersonalizacion.Ventana;
        personalizacion.Owner = this;
        personalizacion.WindowStartupLocation = WindowStartupLocation.Manual;
        Rect area = MonitorWorkArea();
        Rect reloj = ClockBounds();
        personalizacion.Width = Math.Min(personalizacion.Width, area.Width - 24);
        personalizacion.Height = Math.Min(personalizacion.Height, area.Height - 24);
        double margenPanel = Math.Max(0, (PanelSistema.Ancho - reloj.Width) / 2);
        double derecha = reloj.Right + margenPanel + 14;
        double izquierda = reloj.Left - margenPanel - personalizacion.Width - 14;
        bool cabeIzquierda = izquierda >= area.Left;
        bool cabeDerecha = derecha + personalizacion.Width <= area.Right;
        double derechaConRelojMaximo = reloj.Left
            + (HoraReloj.AnchoBase * 1.5 + 38) * AparienciaReloj.EscalaMaxima / 100
                * apariencia.EscalaHorizontal / 100 + 14;
        double horizontal = cabeIzquierda && derechaConRelojMaximo + personalizacion.Width > area.Right
            ? izquierda : (cabeDerecha ? derecha : izquierda);
        personalizacion.Left = Math.Max(area.Left, Math.Min(horizontal, area.Right - personalizacion.Width));
        double altoDeseado = cabeIzquierda || cabeDerecha ? reloj.Top : reloj.Bottom + 14;
        personalizacion.Top = Math.Max(area.Top, Math.Min(altoDeseado, area.Bottom - personalizacion.Height));
        personalizacion.Closed += (sender, args) => {
            if (guardarApariencia.IsEnabled) SaveAppearance();
            panelSistema.MostrarVistaPrevia(false);
            personalizacion = null;
            editorPersonalizacion = null;
            panelSistema.Suspendido = false;
        };
        personalizacion.Show();
    }

    private Rect MonitorWorkArea()
    {
        var pantalla = Screen.FromHandle(clockHandle).WorkingArea;
        var matriz = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        return new Rect(matriz.Transform(new Point(pantalla.Left, pantalla.Top)),
            matriz.Transform(new Point(pantalla.Right, pantalla.Bottom)));
    }

    private Rect ClockBounds()
    {
        DesktopLayer.WindowRect bounds;
        if (!DesktopLayer.GetWindowRect(clockHandle, out bounds)) return new Rect(Left, Top, Width, Height);
        var matriz = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        return new Rect(matriz.Transform(new Point(bounds.Left, bounds.Top)),
            matriz.Transform(new Point(bounds.Right, bounds.Bottom)));
    }

    private void ApplyAppearance()
    {
        panelSistema.Aplicar(apariencia.Panel);
        double baseHeight = apariencia.MostrarFecha ? 120 : 99;
        timeText.Aplicar(apariencia);
        glass.Width = Math.Max(BaseWidth, timeText.Width + 38);
        glass.Height = baseHeight + timeText.Height - HoraReloj.AltoBase;
        AplicarEscala();
        dateText.Foreground = new SolidColorBrush(apariencia.Fecha);
        dateText.Opacity = .92;
        dateText.Visibility = apariencia.MostrarFecha ? Visibility.Visible : Visibility.Collapsed;

        int alpha = (int)Math.Round(apariencia.Opacidad * 255 / 100.0);
        if (apariencia.TipoFondo == AparienciaReloj.Fondo.SinFondo || alpha == 0)
        {
            // A single alpha step keeps hover and dragging available on the layered window.
            body.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            body.BorderBrush = Brushes.Transparent;
            body.Effect = null;
            return;
        }

        Color color = apariencia.ColorFondo;
        body.Background = apariencia.TipoFondo == AparienciaReloj.Fondo.Liso
            ? (Brush)new SolidColorBrush(Tint(color, alpha, 0))
            : Gradient(new Point(0, 0), new Point(.82, 1),
                new[] { Tint(color, alpha + 2, 7), Tint(color, alpha - 2, 2),
                    Tint(color, alpha - 3, -1), Tint(color, alpha + 2, -7) },
                new[] { 0.0, .30, .71, 1.0 });
        body.BorderBrush = Gradient(new Point(.16, 0), new Point(.76, 1),
            new[] { Color.FromArgb((byte)(41 * alpha / 242), 176, 176, 176),
                Color.FromArgb((byte)(16 * alpha / 242), 108, 108, 108), Colors.Transparent },
            new[] { 0.0, .34, 1.0 });
        body.Effect = new DropShadowEffect {
            Color = Colors.Black, BlurRadius = 15, ShadowDepth = 4,
            Direction = 270, Opacity = .82 * alpha / 255
        };
    }

    private void AplicarEscala()
    {
        double escala = apariencia.Escala / 100.0;
        double horizontal = escala * apariencia.EscalaHorizontal / 100;
        double vertical = escala * apariencia.EscalaVertical / 100;
        Width = glass.Width * horizontal;
        Height = glass.Height * vertical;
        double lateral = 11 * horizontal, inferior = 12 * vertical + 5;
        esquinaIzquierda.Margin = new Thickness(lateral + 5, 0, 0, inferior);
        bordeIzquierdo.Margin = new Thickness(lateral, 0, 0, 0);
        bordeInferior.Margin = new Thickness(0, 0, 0, 12 * vertical);
        esquinaDerecha.Margin = new Thickness(0, 0, lateral + 5, inferior);
        bordeDerecho.Margin = new Thickness(0, 0, lateral, 0);
    }

    private Thumb CrearTirador(BordeAjuste borde)
    {
        bool inferior = borde == BordeAjuste.Inferior;
        bool lateral = borde == BordeAjuste.Izquierdo || borde == BordeAjuste.Derecho;
        bool izquierda = borde == BordeAjuste.Izquierdo || borde == BordeAjuste.EsquinaIzquierda;
        var tirador = new Thumb {
            Width = inferior ? 40 : lateral ? 13 : 20,
            Height = inferior ? 13 : lateral ? 40 : 20,
            HorizontalAlignment = inferior ? HorizontalAlignment.Center
                : izquierda ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            VerticalAlignment = lateral ? VerticalAlignment.Center : VerticalAlignment.Bottom,
            Cursor = inferior ? Cursors.SizeNS : lateral ? Cursors.SizeWE : izquierda ? Cursors.SizeNESW : Cursors.SizeNWSE,
            RenderTransformOrigin = new Point(.5, .5),
            RenderTransform = new ScaleTransform(izquierda ? -1 : 1, 1),
            Template = PlantillaTirador,
            Tag = inferior ? MarcaInferior : lateral ? MarcaLateral : MarcaEsquina,
            Visibility = Visibility.Hidden,
            ToolTip = inferior ? "Arrastra hacia arriba o abajo para cambiar la altura"
                : lateral ? "Arrastra hacia los lados para cambiar el ancho" : "Arrastra para cambiar el tamaño"
        };
        string lado = izquierda ? "izquierdo" : "derecho";
        AutomationProperties.SetName(tirador, inferior ? "Cambiar altura desde el borde inferior"
            : lateral ? "Cambiar ancho desde el borde " + lado
            : "Cambiar tamaño desde la esquina inferior " + (izquierda ? "izquierda" : "derecha"));
        tirador.DragStarted += (sender, args) => IniciarAjuste(borde);
        tirador.DragDelta += (sender, args) => AjustarConCursor();
        tirador.DragCompleted += (sender, args) => {
            var inicio = ajuste;
            ajuste = null;
            MostrarTiradores(((Grid)Content).IsMouseOver);
            if (inicio != null && (inicio.Escala != apariencia.Escala ||
                inicio.EscalaVertical != apariencia.EscalaVertical || inicio.EscalaHorizontal != apariencia.EscalaHorizontal))
            {
                guardarNuevaPosicion = true;
                guardarApariencia.Stop();
                guardarApariencia.Start();
            }
            if (editorPersonalizacion != null) editorPersonalizacion.ActualizarEscalaDesdeReloj();
        };
        return tirador;
    }

    private void MostrarTiradores(bool sobreReloj)
    {
        var visible = sobreReloj || ajuste != null ? Visibility.Visible : Visibility.Hidden;
        esquinaIzquierda.Visibility = visible;
        bordeIzquierdo.Visibility = visible;
        bordeInferior.Visibility = visible;
        bordeDerecho.Visibility = visible;
        esquinaDerecha.Visibility = visible;
    }

    private void IniciarAjuste(BordeAjuste borde)
    {
        DesktopLayer.Pixel cursor;
        if (!DesktopLayer.GetCursorPos(out cursor)) return;
        panelSistema.Cerrar();
        ajuste = new AjusteTamano {
            CursorInicial = cursor,
            Ancla = ClockBounds(),
            Monitor = MonitorWorkArea(),
            Escala = apariencia.Escala,
            EscalaVertical = apariencia.EscalaVertical,
            EscalaHorizontal = apariencia.EscalaHorizontal,
            Borde = borde
        };
    }

    private void AjustarConCursor()
    {
        DesktopLayer.Pixel cursor;
        if (ajuste == null || !DesktopLayer.GetCursorPos(out cursor)) return;
        var matriz = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        Vector cambio = matriz.Transform(new Vector(cursor.X - ajuste.CursorInicial.X, cursor.Y - ajuste.CursorInicial.Y));
        if (ajuste.Borde == BordeAjuste.Inferior)
        {
            double alturaBase = glass.Height * ajuste.Escala / 100;
            double alturaDisponible = ajuste.Monitor.Bottom - ajuste.Ancla.Top;
            int vertical = LimitarEscala(ajuste.EscalaVertical + 100 * cambio.Y / alturaBase,
                100 * alturaDisponible / alturaBase);
            if (vertical == apariencia.EscalaVertical) return;
            apariencia.EscalaVertical = vertical;
            AplicarEscala();
            return;
        }

        if (ajuste.Borde == BordeAjuste.Izquierdo || ajuste.Borde == BordeAjuste.Derecho)
        {
            AjustarAncho(cambio.X);
            return;
        }

        double ancho = glass.Width * ajuste.EscalaHorizontal / 100;
        double altura = glass.Height * ajuste.EscalaVertical / 100;
        var diagonal = new Vector(ajuste.Borde == BordeAjuste.EsquinaIzquierda ? -ancho : ancho, altura);
        double proporcion = Vector.Multiply(cambio, diagonal) / diagonal.LengthSquared;
        int escala = LimitarEscala(ajuste.Escala + 100 * proporcion,
            100 * Math.Min(ajuste.Monitor.Width / ancho, ajuste.Monitor.Height / altura));
        if (escala == apariencia.Escala) return;

        apariencia.Escala = escala;
        AplicarEscala();
        double izquierda = ajuste.Borde == BordeAjuste.EsquinaIzquierda ? ajuste.Ancla.Right - Width : ajuste.Ancla.Left;
        Left = Math.Max(ajuste.Monitor.Left, Math.Min(izquierda, ajuste.Monitor.Right - Width));
        Top = Math.Max(ajuste.Monitor.Top, Math.Min(ajuste.Ancla.Top, ajuste.Monitor.Bottom - Height));
    }

    private void AjustarAncho(double delta)
    {
        bool izquierda = ajuste.Borde == BordeAjuste.Izquierdo;
        double anchoBase = glass.Width * ajuste.Escala / 100;
        double disponible = izquierda ? ajuste.Ancla.Right - ajuste.Monitor.Left : ajuste.Monitor.Right - ajuste.Ancla.Left;
        int horizontal = LimitarEscala(ajuste.EscalaHorizontal + 100 * (izquierda ? -delta : delta) / anchoBase,
            100 * disponible / anchoBase);
        if (horizontal == apariencia.EscalaHorizontal) return;
        apariencia.EscalaHorizontal = horizontal;
        AplicarEscala();
        if (izquierda) Left = ajuste.Ancla.Right - Width;
    }

    private static int LimitarEscala(double deseada, double limiteMonitor)
    {
        int maximo = Math.Max(AparienciaReloj.EscalaMinima,
            Math.Min(AparienciaReloj.EscalaMaxima, (int)Math.Floor(limiteMonitor)));
        return Math.Max(AparienciaReloj.EscalaMinima, Math.Min(maximo, (int)Math.Round(deseada)));
    }

    private static Color Tint(Color color, int alpha, int offset)
    {
        return Color.FromArgb(LimitByte(alpha), LimitByte(color.R + offset),
            LimitByte(color.G + offset), LimitByte(color.B + offset));
    }

    private static byte LimitByte(int value)
    {
        return (byte)Math.Max(0, Math.Min(255, value));
    }

    private void SaveAppearance()
    {
        guardarApariencia.Stop();
        apariencia.Guardar(SettingsKey);
        if (guardarNuevaPosicion) SavePosition();
        guardarNuevaPosicion = false;
    }

    private void SavePosition()
    {
        DesktopLayer.WindowRect bounds;
        if (!DesktopLayer.GetWindowRect(clockHandle, out bounds)) return;
        var source = PresentationSource.FromVisual(this);
        if (source == null || source.CompositionTarget == null) return;
        var screen = source.CompositionTarget.TransformFromDevice.Transform(new Point(bounds.Left, bounds.Top));
        var invariant = CultureInfo.InvariantCulture;
        string position = screen.X.ToString("R", invariant) + "," + screen.Y.ToString("R", invariant);
        using (var settings = Registry.CurrentUser.CreateSubKey(SettingsKey))
            settings.SetValue("Position", position);
    }

    private void AttachToDesktop()
    {
        clockHandle = new WindowInteropHelper(this).Handle;
        DesktopLayer.Attach(clockHandle);
    }

    private void StartDrag(MouseButtonEventArgs args)
    {
        DesktopLayer.Pixel pointer;
        DesktopLayer.WindowRect bounds;
        if (!DesktopLayer.GetCursorPos(out pointer) ||
            !DesktopLayer.GetWindowRect(clockHandle, out bounds)) return;
        dragOffset = new DesktopLayer.Pixel { X = pointer.X - bounds.Left, Y = pointer.Y - bounds.Top };
        pressPoint = args.GetPosition(body);
        args.Handled = body.CaptureMouse();
    }

    private void MoveWithPointer(MouseEventArgs args)
    {
        if (!body.IsMouseCaptured || args.LeftButton != MouseButtonState.Pressed) return;
        if (!dragging)
        {
            Vector delta = args.GetPosition(body) - pressPoint;
            double escala = apariencia.Escala / 100.0;
            double vertical = escala * apariencia.EscalaVertical / 100;
            double horizontal = escala * apariencia.EscalaHorizontal / 100;
            if (Math.Abs(delta.X * horizontal) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y * vertical) < SystemParameters.MinimumVerticalDragDistance) return;
            dragging = true;
        }
        DesktopLayer.Pixel pointer;
        if (!DesktopLayer.GetCursorPos(out pointer)) return;
        pointer.X -= dragOffset.X;
        pointer.Y -= dragOffset.Y;
        DesktopLayer.Move(clockHandle, pointer);
    }

    private void FinishPress(MouseButtonEventArgs args)
    {
        if (!body.IsMouseCaptured) return;
        Point pointer = args.GetPosition(body);
        bool click = !dragging && new Rect(body.RenderSize).Contains(pointer);
        body.ReleaseMouseCapture();
        if (click) menuPersonalizar.IsOpen = true;
        args.Handled = true;
    }

    private void RestorePosition()
    {
        var saved = Registry.GetValue(@"HKEY_CURRENT_USER\" + SettingsKey, "Position", null) as string ?? "";
        var parts = saved.Split(',');
        var invariant = CultureInfo.InvariantCulture;
        double left, top;
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, invariant, out left)
            || !double.TryParse(parts[1], NumberStyles.Float, invariant, out top)
            || double.IsNaN(left) || double.IsInfinity(left)
            || double.IsNaN(top) || double.IsInfinity(top))
            return;

        var matrix = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
        Point origin = matrix.Transform(new Point(left, top));
        Point end = matrix.Transform(new Point(left + Width, top + Height));
        var rectangle = PixelRect.FromLTRB((int)origin.X, (int)origin.Y, (int)end.X, (int)end.Y);
        PixelRect visible = PixelRect.Intersect(Screen.FromRectangle(rectangle).WorkingArea, rectangle);
        if (visible.Width >= 70 && visible.Height >= 55)
        {
            Left = left;
            Top = top;
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        timeText.Mostrar(now.ToString("HH:mm", spanish));
        dateText.Text = now.ToString("dddd d 'de' MMMM", spanish);
    }

    private static LinearGradientBrush Gradient(Point start, Point end, Color[] colors, double[] offsets)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        for (int index = 0; index < colors.Length; index++)
            brush.GradientStops.Add(new GradientStop(colors[index], offsets[index]));
        brush.Freeze();
        return brush;
    }
}

internal static class DesktopLayer
{
    private const int ExtendedStyle = -20;
    private const int NoActivateStyle = 0x08000000;
    private const int ToolWindowStyle = 0x00000080;
    private const int TopmostStyle = 0x00000008;
    private const uint PreviousWindow = 3;
    private const uint NoSize = 0x0001;
    private const uint NoMove = 0x0002;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;
    private const uint FrameChanged = 0x0020;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Pixel { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowRect { public int Left, Top, Right, Bottom; }

    internal static void Attach(IntPtr clock)
    {
        int style = GetWindowLong(clock, ExtendedStyle);
        SetWindowLong(clock, ExtendedStyle, style | NoActivateStyle | ToolWindowStyle);
        SetWindowPos(clock, IntPtr.Zero, 0, 0, 0, 0, NoSize | NoMove | NoZOrder | NoActivate | FrameChanged);
        KeepBehindApps(clock);
    }

    internal static void KeepBehindApps(IntPtr clock)
    {
        IntPtr shell = GetShellWindow();
        if (clock == IntPtr.Zero || shell == IntPtr.Zero) return;
        if (IsIconic(clock)) ShowWindow(clock, 4);
        IntPtr preceding = GetWindow(shell, PreviousWindow);
        if (preceding == clock) return;
        if (preceding == IntPtr.Zero || (GetWindowLong(preceding, ExtendedStyle) & TopmostStyle) != 0)
        {
            preceding = new IntPtr(-2);
        }
        SetWindowPos(clock, preceding, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
    }

    internal static void Move(IntPtr window, Pixel location)
    {
        SetWindowPos(window, IntPtr.Zero, location.X, location.Y, 0, 0, NoSize | NoZOrder | NoActivate);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr window, out WindowRect rect);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Pixel point);
}
