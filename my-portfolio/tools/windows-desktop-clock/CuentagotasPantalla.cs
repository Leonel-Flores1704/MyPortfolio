using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Screen = System.Windows.Forms.SystemInformation;

internal sealed class CuentagotasPantalla : Window
{
    private readonly Action<Color?> devolver;
    private DesktopLayer.Pixel? muestra;
    private bool cerrando;

    internal CuentagotasPantalla(Action<Color?> devolver)
    {
        this.devolver = devolver;
        Title = "Cuentagotas";
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        var aviso = new Border {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Color.FromArgb(245, 30, 34, 41)),
            Padding = new Thickness(13, 8, 13, 8), CornerRadius = new CornerRadius(7),
            Margin = new Thickness(0, 20, 0, 0),
            Child = new TextBlock {
                Text = "Haz clic para tomar el color  ·  Esc para cancelar",
                Foreground = Brushes.White, FontSize = 13
            }
        };
        Content = aviso;
        SourceInitialized += (sender, args) => CubrirPantalla();
        Loaded += (sender, args) => CubrirPantalla();
        PreviewMouseLeftButtonDown += (sender, args) => args.Handled = true;
        PreviewMouseLeftButtonUp += (sender, args) => {
            DesktopLayer.Pixel punto;
            if (DesktopLayer.GetCursorPos(out punto)) muestra = punto;
            args.Handled = true;
            Finalizar();
        };
        PreviewMouseRightButtonUp += (sender, args) => {
            args.Handled = true;
            Finalizar();
        };
        PreviewKeyDown += (sender, args) => {
            if (args.Key != Key.Escape) return;
            args.Handled = true;
            Finalizar();
        };
        Deactivated += (sender, args) => {
            if (!cerrando) Finalizar();
        };
        Closing += (sender, args) => cerrando = true;
        Closed += (sender, args) => EntregarMuestra();
    }

    private void Finalizar()
    {
        if (cerrando) return;
        cerrando = true;
        Close();
    }

    private void EntregarMuestra()
    {
        if (!muestra.HasValue)
        {
            devolver(null);
            return;
        }

        // Wait for the compositor to remove the overlay before sampling the underlying pixel.
        var espera = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
        espera.Tick += (sender, args) => {
            espera.Stop();
            devolver(LeerPixel(muestra.Value));
        };
        espera.Start();
    }

    private void CubrirPantalla()
    {
        var area = Screen.VirtualScreen;
        SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1),
            area.Left, area.Top, area.Width, area.Height, 0x0010);
    }

    private static Color? LeerPixel(DesktopLayer.Pixel punto)
    {
        IntPtr contexto = GetDC(IntPtr.Zero);
        if (contexto == IntPtr.Zero) return null;
        try
        {
            uint rgb = GetPixel(contexto, punto.X, punto.Y);
            if (rgb == uint.MaxValue) return null;
            return Color.FromRgb((byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16));
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, contexto);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr ventana, IntPtr orden, int x, int y,
        int ancho, int alto, uint flags);
    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr ventana);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr ventana, IntPtr contexto);
    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(IntPtr contexto, int x, int y);
}
