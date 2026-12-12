using System;
using System.Globalization;
using System.Windows.Media;
using Microsoft.Win32;

internal sealed class AparienciaReloj
{
    internal enum Fondo { Degradado, Liso, SinFondo }
    internal enum EstiloHora { Delgado, Flip, Grueso }

    internal const string FuenteInicial = "Segoe UI Variable Display";
    internal const string ClaveRegistro = @"Software\Codex\RelojEscritorio";
    internal const int EscalaMinima = 60;
    internal const int EscalaMaxima = 175;

    internal int Escala = 100;
    internal int EscalaVertical = 100;
    internal int EscalaHorizontal = 100;
    internal int Digitos = 100;
    internal Color Hora = Colors.WhiteSmoke;
    internal Color Fecha = Color.FromRgb(221, 221, 221);
    internal Color ColorFondo = Color.FromRgb(32, 32, 32);
    internal Fondo TipoFondo = Fondo.Degradado;
    internal int Opacidad = 95;
    internal bool MostrarFecha = true;
    internal string Fuente = FuenteInicial;
    internal int Grosor = 300;
    internal int Ancho = 100;
    internal EstiloHora Estilo = EstiloHora.Delgado;
    internal AparienciaPanel Panel = new AparienciaPanel();

    internal static AparienciaReloj Cargar(string clave)
    {
        var apariencia = new AparienciaReloj();
        var panel = Registry.GetValue(@"HKEY_CURRENT_USER\" + clave, "AparienciaPanel", "") as string;
        apariencia.Panel = AparienciaPanel.Cargar(panel);
        string texto = Registry.GetValue(@"HKEY_CURRENT_USER\" + clave, "Apariencia", "") as string;
        string[] valores = (texto ?? "").Split('|');
        if (valores.Length != 8 && (valores.Length < 12 || valores.Length > 14)) return apariencia;
        apariencia.Escala = Numero(valores[0], EscalaMinima, EscalaMaxima, apariencia.Escala);
        apariencia.Digitos = Numero(valores[1], 65, 150, apariencia.Digitos);
        Color color;
        if (LeerHex(valores[2], out color)) apariencia.Hora = color;
        if (LeerHex(valores[3], out color)) apariencia.Fecha = color;
        if (LeerHex(valores[4], out color)) apariencia.ColorFondo = color;
        apariencia.TipoFondo = (Fondo)Numero(valores[5], 0, 2, (int)apariencia.TipoFondo);
        apariencia.Opacidad = Numero(valores[6], 0, 100, apariencia.Opacidad);
        apariencia.MostrarFecha = valores[7] != "0";
        if (valores.Length >= 12)
        {
            if (!string.IsNullOrWhiteSpace(valores[8])) apariencia.Fuente = valores[8];
            apariencia.Grosor = Numero(valores[9], 100, 900, apariencia.Grosor);
            apariencia.Ancho = Numero(valores[10], 65, 150, apariencia.Ancho);
            apariencia.Estilo = (EstiloHora)Numero(valores[11], 0, 2, (int)apariencia.Estilo);
        }
        if (valores.Length >= 13)
            apariencia.EscalaVertical = Numero(valores[12], EscalaMinima, EscalaMaxima, apariencia.EscalaVertical);
        if (valores.Length == 14)
            apariencia.EscalaHorizontal = Numero(valores[13], EscalaMinima, EscalaMaxima, apariencia.EscalaHorizontal);
        return apariencia;
    }

    internal void Guardar(string clave)
    {
        string texto = string.Join("|", Escala.ToString(CultureInfo.InvariantCulture),
            Digitos.ToString(CultureInfo.InvariantCulture), Hex(Hora), Hex(Fecha), Hex(ColorFondo),
            ((int)TipoFondo).ToString(CultureInfo.InvariantCulture),
            Opacidad.ToString(CultureInfo.InvariantCulture), MostrarFecha ? "1" : "0",
            Fuente, Grosor.ToString(CultureInfo.InvariantCulture), Ancho.ToString(CultureInfo.InvariantCulture),
            ((int)Estilo).ToString(CultureInfo.InvariantCulture), EscalaVertical.ToString(CultureInfo.InvariantCulture),
            EscalaHorizontal.ToString(CultureInfo.InvariantCulture));
        using (var registro = Registry.CurrentUser.CreateSubKey(clave))
        {
            registro.SetValue("Apariencia", texto);
            registro.SetValue("AparienciaPanel", Panel.Serializar());
        }
    }

    internal static string Hex(Color color)
    {
        return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
    }

    internal static bool LeerHex(string texto, out Color color)
    {
        color = Colors.Transparent;
        texto = texto.Trim();
        if (texto.StartsWith("#", StringComparison.Ordinal)) texto = texto.Substring(1);
        if (texto.Length == 3)
            texto = new string(new[] { texto[0], texto[0], texto[1], texto[1], texto[2], texto[2] });
        uint rgb;
        if (texto.Length != 6 || !uint.TryParse(texto, NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out rgb)) return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private static int Numero(string texto, int minimo, int maximo, int valorInicial)
    {
        int numero;
        return int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out numero)
            && numero >= minimo && numero <= maximo ? numero : valorInicial;
    }
}

internal sealed class AparienciaPanel
{
    internal Color Fondo = Color.FromRgb(16, 23, 32);
    internal Color Tarjetas = Color.FromRgb(25, 35, 50);
    internal Color Texto = Color.FromRgb(242, 246, 253);
    internal Color Acento = Color.FromRgb(207, 204, 199);
    internal int Opacidad = 93;

    internal static AparienciaPanel Clara()
    {
        return new AparienciaPanel {
            Fondo = Color.FromRgb(239, 244, 250),
            Tarjetas = Color.FromRgb(255, 255, 255),
            Texto = Color.FromRgb(24, 36, 53),
            Acento = Color.FromRgb(38, 85, 138),
            Opacidad = 98
        };
    }

    internal static AparienciaPanel Cristal()
    {
        return new AparienciaPanel {
            Fondo = Color.FromRgb(20, 43, 66),
            Tarjetas = Color.FromRgb(37, 59, 85),
            Texto = Color.FromRgb(240, 247, 255),
            Acento = Color.FromRgb(169, 220, 255),
            Opacidad = 58
        };
    }

    internal static AparienciaPanel Cargar(string texto)
    {
        var panel = new AparienciaPanel();
        if (texto == "#101720|#192332|#F2F6FD|#AAD1FF|93") return panel;
        string[] datos = (texto ?? "").Split('|');
        if (datos.Length != 5) return panel;
        Color color;
        if (AparienciaReloj.LeerHex(datos[0], out color)) panel.Fondo = color;
        if (AparienciaReloj.LeerHex(datos[1], out color)) panel.Tarjetas = color;
        if (AparienciaReloj.LeerHex(datos[2], out color)) panel.Texto = color;
        if (AparienciaReloj.LeerHex(datos[3], out color)) panel.Acento = color;
        int opacidad;
        if (int.TryParse(datos[4], NumberStyles.None, CultureInfo.InvariantCulture, out opacidad)
            && opacidad >= 0 && opacidad <= 100) panel.Opacidad = opacidad;
        return panel;
    }

    internal string Serializar()
    {
        return string.Join("|", AparienciaReloj.Hex(Fondo), AparienciaReloj.Hex(Tarjetas),
            AparienciaReloj.Hex(Texto), AparienciaReloj.Hex(Acento), Opacidad.ToString(CultureInfo.InvariantCulture));
    }
}
