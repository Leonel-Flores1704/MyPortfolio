using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

internal sealed class SelectorColor
{
    private const string ValorFavoritos = "ColoresFavoritos";
    private static readonly List<Color> UltimosColores = new List<Color>();
    private readonly List<Color> favoritos = CargarFavoritos();
    private readonly Action<Color> cambiarColor;
    private readonly Action<int> cambiarOpacidad;
    private readonly Grid espectro, tono;
    private readonly TextBox hex;
    private readonly Slider opacidad;
    private readonly Color inicial;
    private Color color;
    private double matiz, saturacion, luz;
    private bool sincronizando;

    internal Window Ventana { get; private set; }

    internal SelectorColor(string titulo, Color inicial, int? valorOpacidad, Action<Color> cambiarColor,
        Action<int> cambiarOpacidad, Action tomarColor)
    {
        this.inicial = inicial;
        this.cambiarColor = cambiarColor;
        this.cambiarOpacidad = cambiarOpacidad;
        using (var recurso = Assembly.GetExecutingAssembly().GetManifestResourceStream("SelectorColor.xaml"))
            Ventana = (Window)XamlReader.Load(recurso);
        Ventana.Title = titulo;
        espectro = Campo<Grid>("Espectro");
        tono = Campo<Grid>("Tono");
        hex = Campo<TextBox>("Hex");
        opacidad = Campo<Slider>("Opacidad");
        Campo<DockPanel>("FilaOpacidad").Visibility = valorOpacidad.HasValue ? Visibility.Visible : Visibility.Collapsed;
        opacidad.Value = valorOpacidad ?? 100;
        RecibirColor(inicial);
        CargarPaleta();
        MostrarFavoritos();

        VincularArrastre(espectro, punto => {
            saturacion = Unidad(punto.X / espectro.ActualWidth);
            luz = 1 - Unidad(punto.Y / espectro.ActualHeight);
            ElegirEspectro();
        });
        VincularArrastre(tono, punto => {
            matiz = Unidad(punto.X / tono.ActualWidth) * 360;
            ElegirEspectro();
        });
        espectro.KeyDown += (sender, args) => {
            switch (args.Key)
            {
                case Key.Left: saturacion = Unidad(saturacion - .02); break;
                case Key.Right: saturacion = Unidad(saturacion + .02); break;
                case Key.Up: luz = Unidad(luz + .02); break;
                case Key.Down: luz = Unidad(luz - .02); break;
                default: return;
            }
            args.Handled = true;
            ElegirEspectro();
        };
        tono.KeyDown += (sender, args) => {
            if (args.Key != Key.Left && args.Key != Key.Right) return;
            matiz = (matiz + (args.Key == Key.Left ? 357 : 3)) % 360;
            args.Handled = true;
            ElegirEspectro();
        };
        espectro.SizeChanged += (sender, args) => PosicionarMarcas();
        tono.SizeChanged += (sender, args) => PosicionarMarcas();
        hex.TextChanged += (sender, args) => {
            if (sincronizando) return;
            Color lectura;
            bool valido = AparienciaReloj.LeerHex(hex.Text, out lectura);
            Campo<TextBlock>("ErrorHex").Visibility = valido ? Visibility.Collapsed : Visibility.Visible;
            if (valido) ElegirColor(lectura, false);
            else ActualizarBotonFavoritos();
        };
        opacidad.ValueChanged += (sender, args) => {
            MostrarOpacidad();
            if (!sincronizando) cambiarOpacidad((int)opacidad.Value);
        };
        Campo<Button>("Tomar").Click += (sender, args) => tomarColor();
        Campo<Button>("GuardarFavorito").Click += (sender, args) => GuardarFavorito();
        Campo<Button>("Listo").Click += (sender, args) => Ventana.Close();
        Ventana.PreviewKeyDown += (sender, args) => {
            if (args.Key != Key.Escape) return;
            args.Handled = true;
            Ventana.Close();
        };
        Ventana.Closed += (sender, args) => {
            if (color == this.inicial) return;
            UltimosColores.Remove(color);
            UltimosColores.Insert(0, color);
            if (UltimosColores.Count > 8) UltimosColores.RemoveAt(8);
        };
    }

    internal void RecibirColor(Color nuevo)
    {
        color = nuevo;
        Descomponer(nuevo);
        Mostrar(true);
    }

    internal void RecibirOpacidad(int valor)
    {
        sincronizando = true;
        opacidad.Value = valor;
        sincronizando = false;
    }

    private T Campo<T>(string nombre) where T : FrameworkElement
    {
        return (T)Ventana.FindName(nombre);
    }

    private void ElegirColor(Color nuevo, bool escribirHex = true)
    {
        Descomponer(nuevo);
        AplicarColor(nuevo, escribirHex);
    }

    private void ElegirEspectro()
    {
        AplicarColor(DesdeHsv(matiz, saturacion, luz), true);
    }

    private void AplicarColor(Color nuevo, bool escribirHex)
    {
        bool cambio = nuevo != color;
        color = nuevo;
        Mostrar(escribirHex);
        if (cambio) cambiarColor(nuevo);
    }

    private void Mostrar(bool escribirHex)
    {
        if (escribirHex)
        {
            sincronizando = true;
            hex.Text = AparienciaReloj.Hex(color);
            Campo<TextBlock>("ErrorHex").Visibility = Visibility.Collapsed;
            sincronizando = false;
        }
        Campo<Rectangle>("BaseEspectro").Fill = new SolidColorBrush(DesdeHsv(matiz, 1, 1));
        Campo<Border>("MarcaTono").Background = new SolidColorBrush(DesdeHsv(matiz, 1, 1));
        var transparente = color;
        transparente.A = 0;
        opacidad.Background = new LinearGradientBrush(transparente, color, 0);
        PosicionarMarcas();
        MostrarOpacidad();
        ActualizarBotonFavoritos();
    }

    private void MostrarOpacidad()
    {
        var muestra = color;
        muestra.A = (byte)Math.Round(255 * opacidad.Value / 100);
        Campo<Border>("Muestra").Background = new SolidColorBrush(muestra);
        Campo<TextBlock>("Porcentaje").Text = opacidad.Value.ToString("0", CultureInfo.CurrentCulture) + " %";
    }

    private void PosicionarMarcas()
    {
        var punto = Campo<Border>("MarcaEspectro");
        Canvas.SetLeft(punto, 7 + saturacion * Math.Max(0, espectro.ActualWidth - 14) - 7.5);
        Canvas.SetTop(punto, 7 + (1 - luz) * Math.Max(0, espectro.ActualHeight - 14) - 7.5);
        Canvas.SetLeft(Campo<Border>("MarcaTono"), 7 + matiz / 360 * Math.Max(0, tono.ActualWidth - 14) - 7.5);
    }

    private static void VincularArrastre(Grid zona, Action<Point> elegir)
    {
        Action<MouseEventArgs> seleccionar = args => {
            Point punto = args.GetPosition(zona);
            elegir(new Point(
                (punto.X - 7) * zona.ActualWidth / Math.Max(1, zona.ActualWidth - 14),
                (punto.Y - 7) * zona.ActualHeight / Math.Max(1, zona.ActualHeight - 14)));
        };
        zona.MouseLeftButtonDown += (sender, args) => {
            zona.Focus();
            if (zona.CaptureMouse()) seleccionar(args);
            args.Handled = true;
        };
        zona.MouseMove += (sender, args) => {
            if (zona.IsMouseCaptured && args.LeftButton == MouseButtonState.Pressed) seleccionar(args);
        };
        zona.MouseLeftButtonUp += (sender, args) => {
            if (!zona.IsMouseCaptured) return;
            seleccionar(args);
            zona.ReleaseMouseCapture();
            args.Handled = true;
        };
    }

    private void CargarPaleta()
    {
        var paleta = Campo<UniformGrid>("Paleta");
        for (int indice = 0; indice < 10; indice++)
            AgregarMuestra(paleta, DesdeHsv(0, 0, 1 - indice / 9.0));

        double[] saturaciones = { .24, .5, .75, 1, .91 };
        double[] luces = { 1, .98, .95, .87, .55 };
        for (int fila = 0; fila < saturaciones.Length; fila++)
            for (int indice = 0; indice < 10; indice++)
                AgregarMuestra(paleta, DesdeHsv(indice * 36, saturaciones[fila], luces[fila]));

        var recientes = Campo<UniformGrid>("Recientes");
        foreach (Color reciente in UltimosColores)
            AgregarMuestra(recientes, reciente);
        Campo<StackPanel>("FilaRecientes").Visibility = UltimosColores.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private static List<Color> CargarFavoritos()
    {
        var valores = Registry.GetValue(@"HKEY_CURRENT_USER\" + AparienciaReloj.ClaveRegistro,
            ValorFavoritos, null) as string[];
        var colores = new List<Color>();
        foreach (string valor in valores ?? new string[0])
        {
            Color muestra;
            if (AparienciaReloj.LeerHex(valor, out muestra) && !colores.Contains(muestra))
                colores.Add(muestra);
        }
        return colores;
    }

    private void GuardarFavorito()
    {
        if (favoritos.Contains(color)) return;
        var error = Campo<TextBlock>("ErrorFavorito");
        try
        {
            var valores = favoritos.Concat(new[] { color }).Select(AparienciaReloj.Hex).ToArray();
            using (var registro = Registry.CurrentUser.CreateSubKey(AparienciaReloj.ClaveRegistro))
                registro.SetValue(ValorFavoritos, valores, RegistryValueKind.MultiString);
        }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException)) throw;
            error.Visibility = Visibility.Visible;
            return;
        }
        error.Visibility = Visibility.Collapsed;
        favoritos.Add(color);
        MostrarFavoritos();
    }

    private void MostrarFavoritos()
    {
        var panel = Campo<WrapPanel>("Favoritos");
        panel.Children.Clear();
        foreach (Color favorito in favoritos)
            AgregarMuestra(panel, favorito, true);
        Campo<TextBlock>("SinFavoritos").Visibility = favoritos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ActualizarBotonFavoritos();
    }

    private void ActualizarBotonFavoritos()
    {
        var boton = Campo<Button>("GuardarFavorito");
        Color lectura;
        bool valido = AparienciaReloj.LeerHex(hex.Text, out lectura);
        bool guardado = favoritos.Contains(color);
        boton.IsEnabled = valido && !guardado;
        boton.Opacity = boton.IsEnabled ? 1 : .48;
        boton.ToolTip = !valido ? "Corrige el color hexadecimal para guardarlo."
            : guardado ? "Este color ya está guardado." : "Guardar el color actual en favoritos";
    }

    private void AgregarMuestra(Panel panel, Color muestra, bool favorito = false)
    {
        string valor = AparienciaReloj.Hex(muestra);
        var boton = new Button { Background = new SolidColorBrush(muestra), Margin = new Thickness(2),
            Padding = new Thickness(0), ToolTip = valor };
        if (favorito)
        {
            boton.Width = 29;
            boton.Height = 24;
        }
        AutomationProperties.SetName(boton, (favorito ? "Usar favorito " : "Elegir ") + valor);
        boton.Click += (sender, args) => ElegirColor(muestra);
        panel.Children.Add(boton);
    }

    private void Descomponer(Color muestra)
    {
        double rojo = muestra.R / 255.0, verde = muestra.G / 255.0, azul = muestra.B / 255.0;
        luz = Math.Max(rojo, Math.Max(verde, azul));
        double delta = luz - Math.Min(rojo, Math.Min(verde, azul));
        saturacion = luz == 0 ? 0 : delta / luz;
        if (delta == 0) return;
        if (luz == rojo) matiz = 60 * (verde - azul) / delta;
        else if (luz == verde) matiz = 60 * ((azul - rojo) / delta + 2);
        else matiz = 60 * ((rojo - verde) / delta + 4);
        if (matiz < 0) matiz += 360;
    }

    private static Color DesdeHsv(double matiz, double saturacion, double brillo)
    {
        double sector = (matiz % 360) / 60;
        double croma = brillo * saturacion;
        double baseColor = brillo - croma;
        double intermedio = croma * (1 - Math.Abs(sector % 2 - 1));
        double rojo, verde, azul;
        switch ((int)sector)
        {
            case 0: rojo = croma; verde = intermedio; azul = 0; break;
            case 1: rojo = intermedio; verde = croma; azul = 0; break;
            case 2: rojo = 0; verde = croma; azul = intermedio; break;
            case 3: rojo = 0; verde = intermedio; azul = croma; break;
            case 4: rojo = intermedio; verde = 0; azul = croma; break;
            default: rojo = croma; verde = 0; azul = intermedio; break;
        }
        return Color.FromRgb((byte)Math.Round((rojo + baseColor) * 255),
            (byte)Math.Round((verde + baseColor) * 255), (byte)Math.Round((azul + baseColor) * 255));
    }

    private static double Unidad(double valor) { return Math.Max(0, Math.Min(1, valor)); }
}
