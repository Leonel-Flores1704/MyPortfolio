using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal sealed class HoraReloj : FrameworkElement
{
    internal const double AnchoBase = 232;
    internal const double AltoBase = 65;

    private static readonly DependencyProperty PasoProperty = DependencyProperty.Register(
        "Paso", typeof(double), typeof(HoraReloj),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Brush Cara = Pincel(230, 36, 40, 49);
    private static readonly Brush Tapa = Pincel(28, 168, 190, 222);
    private static readonly Brush Junta = Pincel(168, 10, 12, 17);
    private static readonly Pen Marco = new Pen(Pincel(84, 154, 171, 194), 1);
    private Typeface fuente;
    private Brush tinta;
    private AparienciaReloj.EstiloHora estilo;
    private double ancho, alto;
    private string hora = "";
    private string anterior = "";

    internal void Aplicar(AparienciaReloj apariencia, string fuentePrevia = null)
    {
        if (estilo != apariencia.Estilo)
        {
            BeginAnimation(PasoProperty, null);
            anterior = hora;
        }
        estilo = apariencia.Estilo;
        string elegida = fuentePrevia ?? apariencia.Fuente;
        string familia = elegida == AparienciaReloj.FuenteInicial
            ? AparienciaReloj.FuenteInicial + ", Segoe UI" : elegida;
        fuente = new Typeface(new FontFamily(familia), FontStyles.Normal,
            FontWeight.FromOpenTypeWeight(apariencia.Grosor), FontStretches.Normal);
        tinta = new SolidColorBrush(apariencia.Hora);
        ancho = apariencia.Ancho / 100.0;
        alto = apariencia.Digitos / 100.0;
        Width = AnchoBase * ancho;
        Height = AltoBase * alto;
        InvalidateVisual();
    }

    internal void Mostrar(string texto)
    {
        if (hora == texto) return;
        anterior = hora;
        hora = texto;
        if (estilo == AparienciaReloj.EstiloHora.Flip && anterior.Length == 5 && SystemParameters.ClientAreaAnimation)
            BeginAnimation(PasoProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(340),
                FillBehavior.Stop));
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new HoraAutomationPeer(this);
    }

    protected override void OnRender(DrawingContext dibujo)
    {
        base.OnRender(dibujo);
        if (fuente == null || hora.Length != 5) return;
        if (estilo == AparienciaReloj.EstiloHora.Flip)
        {
            double altoTarjeta = Math.Max(1, ActualHeight - 2);
            double anchoTarjeta = 92 * ancho;
            double centroX = ActualWidth / 2;
            double salto = 10 * ancho;
            var izquierda = new Rect(centroX - salto - anchoTarjeta, 1, anchoTarjeta, altoTarjeta);
            var derecha = new Rect(centroX + salto, 1, anchoTarjeta, altoTarjeta);
            double paso = (double)GetValue(PasoProperty);
            string horas = hora.Substring(0, 2), minutos = hora.Substring(3, 2);
            DibujarTarjeta(dibujo, izquierda, horas, anterior.Length == 5 ? anterior.Substring(0, 2) : horas, paso);
            DibujarTarjeta(dibujo, derecha, minutos, anterior.Length == 5 ? anterior.Substring(3, 2) : minutos, paso);
            dibujo.DrawEllipse(tinta, null, new Point(centroX, ActualHeight * .37), 2 * ancho, 2 * alto);
            dibujo.DrawEllipse(tinta, null, new Point(centroX, ActualHeight * .63), 2 * ancho, 2 * alto);
            return;
        }
        DibujarTexto(dibujo, hora, new Rect(RenderSize),
            estilo == AparienciaReloj.EstiloHora.Grueso ? 63 : 55);
    }

    private void DibujarTarjeta(DrawingContext dibujo, Rect tarjeta, string texto, string previo, double paso)
    {
        double radio = 8 * Math.Min(ancho, alto);
        double eje = tarjeta.Top + tarjeta.Height / 2;
        var superior = new Rect(tarjeta.Left, tarjeta.Top, tarjeta.Width, tarjeta.Height / 2);
        var inferior = new Rect(tarjeta.Left, eje, tarjeta.Width, tarjeta.Height / 2);
        dibujo.DrawRoundedRectangle(Cara, Marco, tarjeta, radio, radio);
        var recorte = new RectangleGeometry(tarjeta, radio, radio);
        dibujo.PushClip(recorte);
        dibujo.DrawRectangle(Tapa, null, superior);
        if (paso >= 1 || texto == previo)
        {
            DibujarTexto(dibujo, texto, tarjeta, 55);
        }
        else
        {
            bool bajando = paso < .5;
            DibujarMitad(dibujo, superior, tarjeta, texto, bajando ? 0 : 1, eje);
            DibujarMitad(dibujo, inferior, tarjeta, previo, 1, eje);
            DibujarMitad(dibujo, bajando ? superior : inferior, tarjeta, bajando ? previo : texto,
                bajando ? 1 - paso * 2 : (paso - .5) * 2, eje);
        }
        dibujo.DrawRectangle(Junta, null, new Rect(tarjeta.Left, eje - .65, tarjeta.Width, 1.3));
        dibujo.Pop();
    }

    private void DibujarMitad(DrawingContext dibujo, Rect region, Rect tarjeta, string texto, double escala, double eje)
    {
        if (escala <= 0) return;
        dibujo.PushClip(new RectangleGeometry(region));
        dibujo.PushTransform(new ScaleTransform(1, escala, 0, eje));
        if (escala < 1) dibujo.DrawRectangle(Cara, null, region);
        DibujarTexto(dibujo, texto, tarjeta, 55);
        dibujo.Pop();
        dibujo.Pop();
    }

    private void DibujarTexto(DrawingContext dibujo, string texto, Rect area, double tamano)
    {
        var formato = new FormattedText(texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            fuente, tamano, tinta, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        Geometry glifos = formato.BuildGeometry(new Point(0, 0));
        Rect limites = glifos.Bounds;
        if (limites.IsEmpty || limites.Width <= 0 || limites.Height <= 0) return;
        double escalaX = Math.Min(ancho, (area.Width - 8) / limites.Width);
        double escalaY = Math.Min(alto, (area.Height - 6) / limites.Height);
        double centroX = area.Left + area.Width / 2;
        double centroY = area.Top + area.Height / 2;
        dibujo.PushTransform(new TranslateTransform(centroX, centroY));
        dibujo.PushTransform(new ScaleTransform(escalaX, escalaY));
        dibujo.PushTransform(new TranslateTransform(-limites.Left - limites.Width / 2,
            -limites.Top - limites.Height / 2));
        dibujo.DrawGeometry(tinta, null, glifos);
        dibujo.Pop();
        dibujo.Pop();
        dibujo.Pop();
    }

    private static Brush Pincel(byte alpha, byte rojo, byte verde, byte azul)
    {
        var pincel = new SolidColorBrush(Color.FromArgb(alpha, rojo, verde, azul));
        pincel.Freeze();
        return pincel;
    }

    private sealed class HoraAutomationPeer : FrameworkElementAutomationPeer
    {
        internal HoraAutomationPeer(HoraReloj elemento) : base(elemento) { }
        protected override string GetNameCore() { return "Hora"; }
        protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Text; }
        protected override string GetHelpTextCore() { return ((HoraReloj)Owner).hora; }
    }
}
