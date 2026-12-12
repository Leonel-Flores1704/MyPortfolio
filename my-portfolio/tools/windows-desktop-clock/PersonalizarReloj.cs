using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

internal sealed class PersonalizarReloj
{
    private const string ValorFuentesFavoritas = "FuentesFavoritas";
    private static readonly string PaletaOscura = new AparienciaPanel().Serializar();
    private static readonly string PaletaClara = AparienciaPanel.Clara().Serializar();
    private static readonly string PaletaCristal = AparienciaPanel.Cristal().Serializar();
    private static readonly Brush EstiloActivo = new SolidColorBrush(Color.FromRgb(64, 62, 60));
    private static readonly Brush EstiloInactivo = new SolidColorBrush(Color.FromRgb(52, 51, 51));

    internal Window Ventana { get; private set; }

    private AparienciaReloj apariencia;
    private readonly Action<AparienciaReloj> aplicar;
    private readonly Action<bool> mostrarVistaPanel;
    private readonly Action<string> previsualizarFuente;
    private readonly TabControl pestanas;
    private readonly TabItem pestanaPanel;
    private readonly Slider escala, digitos, opacidad, grosor, ancho, opacidadPanel;
    private readonly ComboBox fuente;
    private readonly FuenteDisponible[] fuentesDisponibles;
    private readonly ListCollectionView vistaFuentes;
    private readonly HashSet<string> fuentesFavoritas;
    private readonly CheckBox mostrarFecha;
    private readonly RadioButton degradado, liso, sinFondo;
    private readonly RadioButton delgado, flip, grueso;
    private readonly TextBox horaHex, fechaHex, fondoHex;
    private bool sincronizando;
    private bool normalizandoNumero;
    private TextBox numeroEnEdicion;
    private UIElement listaFuentes;
    private TextBox buscarFuente;
    private TextBlock sinFuentes;
    private TextBlock errorFuenteFavorita;
    private ScrollViewer desplazamientoFuentes;
    private FuenteDisponible fuenteEnVista;
    private bool cerrada;
    private CuentagotasPantalla cuentagotas;
    private SelectorColor selector;

    private sealed class OrdenFuentes : IComparer
    {
        public int Compare(object izquierda, object derecha)
        {
            var primera = (FuenteDisponible)izquierda;
            var segunda = (FuenteDisponible)derecha;
            int ordenFavoritas = segunda.Favorita.CompareTo(primera.Favorita);
            return ordenFavoritas != 0 ? ordenFavoritas
                : StringComparer.CurrentCultureIgnoreCase.Compare(primera.Nombre, segunda.Nombre);
        }
    }

    private sealed class FuenteDisponible : INotifyPropertyChanged
    {
        public string Nombre { get; private set; }
        public bool Favorita { get; private set; }
        public string AccionFavorita { get { return (Favorita ? "Quitar de favoritas: " : "Guardar como favorita: ") + Nombre; } }
        public event PropertyChangedEventHandler PropertyChanged;

        internal FuenteDisponible(string nombre, bool favorita)
        {
            Nombre = nombre;
            Favorita = favorita;
        }

        internal void Marcar(bool favorita)
        {
            Favorita = favorita;
            var cambio = PropertyChanged;
            if (cambio == null) return;
            cambio(this, new PropertyChangedEventArgs("Favorita"));
            cambio(this, new PropertyChangedEventArgs("AccionFavorita"));
        }
    }

    internal PersonalizarReloj(AparienciaReloj apariencia, Action<AparienciaReloj> aplicar,
        Action<bool> mostrarVistaPanel, Action<string> previsualizarFuente)
    {
        this.apariencia = apariencia;
        this.aplicar = aplicar;
        this.mostrarVistaPanel = mostrarVistaPanel;
        this.previsualizarFuente = previsualizarFuente;
        using (var plantilla = Assembly.GetExecutingAssembly().GetManifestResourceStream("PersonalizarReloj.xaml"))
            Ventana = (Window)XamlReader.Load(plantilla);

        pestanas = Campo<TabControl>("Pestanas");
        pestanaPanel = Campo<TabItem>("PestanaPanel");
        escala = Campo<Slider>("Escala");
        escala.Minimum = AparienciaReloj.EscalaMinima;
        escala.Maximum = AparienciaReloj.EscalaMaxima;
        digitos = Campo<Slider>("Digitos");
        opacidad = Campo<Slider>("Opacidad");
        opacidadPanel = Campo<Slider>("PanelOpacidad");
        grosor = Campo<Slider>("Grosor");
        ancho = Campo<Slider>("Ancho");
        fuente = Campo<ComboBox>("Fuente");
        var guardadas = Registry.GetValue(@"HKEY_CURRENT_USER\" + AparienciaReloj.ClaveRegistro,
            ValorFuentesFavoritas, null) as string[];
        fuentesFavoritas = new HashSet<string>(guardadas ?? new string[0], StringComparer.OrdinalIgnoreCase);
        fuentesDisponibles = Fonts.SystemFontFamilies.Select(familia => familia.Source)
            .Where(nombre => !nombre.Contains("|"))
            .Concat(new[] { AparienciaReloj.FuenteInicial })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(nombre => new FuenteDisponible(nombre, fuentesFavoritas.Contains(nombre))).ToArray();
        vistaFuentes = new ListCollectionView(fuentesDisponibles) { CustomSort = new OrdenFuentes() };
        fuente.ItemsSource = vistaFuentes;
        degradado = Campo<RadioButton>("Degradado");
        liso = Campo<RadioButton>("Liso");
        sinFondo = Campo<RadioButton>("SinFondo");
        delgado = Campo<RadioButton>("Delgado");
        flip = Campo<RadioButton>("Flip");
        grueso = Campo<RadioButton>("Grueso");
        mostrarFecha = Campo<CheckBox>("MostrarFecha");
        horaHex = Campo<TextBox>("HoraHex");
        fechaHex = Campo<TextBox>("FechaHex");
        fondoHex = Campo<TextBox>("FondoHex");
        Sincronizar();

        escala.ValueChanged += (sender, args) => Editar(() => this.apariencia.Escala = (int)escala.Value);
        digitos.ValueChanged += (sender, args) => Editar(() => this.apariencia.Digitos = (int)digitos.Value);
        opacidad.ValueChanged += (sender, args) => Editar(() => this.apariencia.Opacidad = (int)opacidad.Value);
        opacidadPanel.ValueChanged += (sender, args) => Editar(() => this.apariencia.Panel.Opacidad = (int)opacidadPanel.Value);
        grosor.ValueChanged += (sender, args) => Editar(() => this.apariencia.Grosor = (int)grosor.Value);
        ancho.ValueChanged += (sender, args) => Editar(() => this.apariencia.Ancho = (int)ancho.Value);
        VincularNumero("EscalaPct", escala);
        VincularNumero("OpacidadPct", opacidad);
        VincularNumero("PanelOpacidadPct", opacidadPanel);
        VincularNumero("GrosorValor", grosor, false);
        VincularNumero("DigitosPct", digitos);
        VincularNumero("AnchoPct", ancho);
        fuente.SelectionChanged += (sender, args) => {
            var familia = fuente.SelectedItem as FuenteDisponible;
            if (sincronizando || familia == null) return;
            MostrarFuentePrevia(null);
            fuente.Tag = familia.Nombre;
            Editar(() => this.apariencia.Fuente = familia.Nombre);
        };
        fuente.DropDownOpened += (sender, args) => VincularVistaFuentes();
        fuente.DropDownClosed += (sender, args) => {
            MostrarFuentePrevia(null);
            if (buscarFuente != null) buscarFuente.Clear();
        };
        mostrarFecha.Click += (sender, args) => Editar(() => this.apariencia.MostrarFecha = mostrarFecha.IsChecked == true);
        degradado.Checked += (sender, args) => Editar(() => this.apariencia.TipoFondo = AparienciaReloj.Fondo.Degradado);
        liso.Checked += (sender, args) => Editar(() => this.apariencia.TipoFondo = AparienciaReloj.Fondo.Liso);
        sinFondo.Checked += (sender, args) => Editar(() => this.apariencia.TipoFondo = AparienciaReloj.Fondo.SinFondo);
        delgado.Checked += (sender, args) => EstiloTipografico(AparienciaReloj.EstiloHora.Delgado,
            AparienciaReloj.FuenteInicial, 300, 100, 100);
        flip.Checked += (sender, args) => EstiloTipografico(AparienciaReloj.EstiloHora.Flip,
            "Bahnschrift", 650, 105, 105);
        grueso.Checked += (sender, args) => EstiloTipografico(AparienciaReloj.EstiloHora.Grueso,
            "Arial Black", 900, 130, 117);
        VincularColor(horaHex, color => this.apariencia.Hora = color);
        VincularColor(fechaHex, color => this.apariencia.Fecha = color);
        VincularColor(fondoHex, color => this.apariencia.ColorFondo = color);
        VincularSelector("Hora", horaHex, "Color de la hora", () => this.apariencia.Hora);
        VincularSelector("Fecha", fechaHex, "Color de la fecha", () => this.apariencia.Fecha);
        VincularSelector("Fondo", fondoHex, "Color del fondo del reloj", () => this.apariencia.ColorFondo, opacidad);
        Campo<Button>("TomarHora").Click += (sender, args) => TomarColor(horaHex);
        Campo<Button>("TomarFecha").Click += (sender, args) => TomarColor(fechaHex);
        Campo<Button>("TomarFondo").Click += (sender, args) => TomarColor(fondoHex);
        VincularColorPanel("PanelFondo", "Color del fondo del panel", () => this.apariencia.Panel.Fondo,
            color => this.apariencia.Panel.Fondo = color, opacidadPanel);
        VincularColorPanel("PanelTarjetas", "Color de las tarjetas", () => this.apariencia.Panel.Tarjetas,
            color => this.apariencia.Panel.Tarjetas = color, opacidadPanel);
        VincularColorPanel("PanelTexto", "Color del texto del panel", () => this.apariencia.Panel.Texto,
            color => this.apariencia.Panel.Texto = color);
        VincularColorPanel("PanelAcento", "Color de acento del panel", () => this.apariencia.Panel.Acento,
            color => this.apariencia.Panel.Acento = color);
        Campo<Button>("PanelOscuro").Click += (sender, args) => AplicarEstiloPanel(new AparienciaPanel());
        Campo<Button>("PanelClaro").Click += (sender, args) => AplicarEstiloPanel(AparienciaPanel.Clara());
        Campo<Button>("PanelCristal").Click += (sender, args) => AplicarEstiloPanel(AparienciaPanel.Cristal());
        pestanas.SelectionChanged += (sender, args) => {
            if (args.Source != pestanas) return;
            if (selector != null) selector.Ventana.Close();
            ActualizarVistaPanel();
        };
        Ventana.IsVisibleChanged += (sender, args) => ActualizarVistaPanel();

        Campo<Button>("Grafito").Click += (sender, args) => Estilo(new AparienciaReloj());
        Campo<Button>("Cristal").Click += (sender, args) => Estilo(new AparienciaReloj {
            Hora = Color.FromRgb(232, 246, 255), Fecha = Color.FromRgb(206, 227, 248),
            ColorFondo = Color.FromRgb(33, 51, 71), Opacidad = 48
        });
        Campo<Button>("Azul").Click += (sender, args) => Estilo(new AparienciaReloj {
            Hora = Color.FromRgb(143, 197, 255), Fecha = Color.FromRgb(207, 224, 249),
            ColorFondo = Color.FromRgb(19, 34, 58), TipoFondo = AparienciaReloj.Fondo.Liso, Opacidad = 89
        });
        Campo<Button>("Minimal").Click += (sender, args) => Estilo(new AparienciaReloj {
            TipoFondo = AparienciaReloj.Fondo.SinFondo, MostrarFecha = false
        });
        Campo<Button>("Restablecer").Click += (sender, args) => {
            if (pestanas.SelectedItem == pestanaPanel)
            {
                AplicarEstiloPanel(new AparienciaPanel());
                return;
            }
            this.apariencia = new AparienciaReloj { Panel = this.apariencia.Panel };
            Sincronizar();
            aplicar(this.apariencia);
        };
        Campo<Button>("Listo").Click += (sender, args) => Ventana.Close();
        Ventana.Closed += (sender, args) => {
            cerrada = true;
            MostrarFuentePrevia(null);
            if (cuentagotas != null && cuentagotas.IsVisible) cuentagotas.Close();
        };
        Ventana.PreviewKeyDown += (sender, args) => {
            if (args.Key != Key.Escape) return;
            args.Handled = true;
            if (fuente.IsDropDownOpen)
                fuente.IsDropDownOpen = false;
            else
                Ventana.Close();
        };
    }

    private T Campo<T>(string nombre) where T : FrameworkElement
    {
        return (T)Ventana.FindName(nombre);
    }

    private void VincularNumero(string nombre, Slider deslizador, bool porcentaje = true)
    {
        var campo = Campo<TextBox>(nombre);
        string ayuda = string.Format(CultureInfo.CurrentCulture, "{0:0}–{1:0}{2}",
            deslizador.Minimum, deslizador.Maximum, porcentaje ? " %" : "");
        campo.ToolTip = ayuda;
        AutomationProperties.SetHelpText(campo, "Valor permitido: " + ayuda);
        campo.TextChanged += (sender, args) => {
            if (sincronizando || normalizandoNumero) return;
            string entrada = campo.Text.Trim();
            if (porcentaje && entrada.EndsWith("%", StringComparison.Ordinal))
                entrada = entrada.Substring(0, entrada.Length - 1).TrimEnd();
            int valor;
            bool valido = int.TryParse(entrada, NumberStyles.None, CultureInfo.CurrentCulture, out valor)
                && valor >= deslizador.Minimum && valor <= deslizador.Maximum;
            if (!valido)
            {
                campo.Foreground = Brushes.PeachPuff;
                return;
            }
            campo.ClearValue(Control.ForegroundProperty);
            numeroEnEdicion = campo;
            try { deslizador.Value = valor; }
            finally { numeroEnEdicion = null; }
        };
        campo.GotKeyboardFocus += (sender, args) => campo.SelectAll();
        campo.LostKeyboardFocus += (sender, args) => MostrarNumero(nombre, deslizador.Value, porcentaje);
        Ventana.PreviewKeyDown += (sender, args) => {
            if (fuente.IsDropDownOpen || !campo.IsKeyboardFocusWithin ||
                (args.Key != Key.Enter && args.Key != Key.Escape)) return;
            MostrarNumero(nombre, deslizador.Value, porcentaje);
            campo.SelectAll();
            args.Handled = true;
        };
    }

    private void MostrarNumero(string nombre, double valor, bool porcentaje = true)
    {
        var campo = Campo<TextBox>(nombre);
        if (numeroEnEdicion == campo) return;
        normalizandoNumero = true;
        string texto = ((int)valor).ToString(CultureInfo.CurrentCulture) + (porcentaje ? " %" : "");
        if (campo.Text != texto) campo.Text = texto;
        campo.ClearValue(Control.ForegroundProperty);
        normalizandoNumero = false;
    }

    private void VincularVistaFuentes()
    {
        var popup = (Popup)fuente.Template.FindName("PART_Popup", fuente);
        if (popup == null || popup.Child == null) return;
        if (popup.Child != listaFuentes)
        {
            listaFuentes = popup.Child;
            buscarFuente = (TextBox)fuente.Template.FindName("BuscarFuente", fuente);
            sinFuentes = (TextBlock)fuente.Template.FindName("SinFuentes", fuente);
            errorFuenteFavorita = (TextBlock)fuente.Template.FindName("ErrorFuenteFavorita", fuente);
            desplazamientoFuentes = (ScrollViewer)fuente.Template.FindName("DesplazamientoFuentes", fuente);
            buscarFuente.TextChanged += (sender, args) => FiltrarFuentes();
            buscarFuente.PreviewKeyDown += (sender, args) => {
                if (args.Key != Key.Enter) return;
                args.Handled = true;
                if (fuente.Items.Count == 0) return;
                fuente.SelectedItem = fuenteEnVista ?? (FuenteDisponible)fuente.Items[0];
                fuente.IsDropDownOpen = false;
            };
            listaFuentes.MouseMove += (sender, args) => PrevisualizarElemento(args.OriginalSource as DependencyObject);
            listaFuentes.MouseLeave += (sender, args) => MostrarFuentePrevia(null);
            listaFuentes.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(AlternarFuenteFavorita));
            listaFuentes.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((sender, args) =>
                Ventana.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => {
                    if (!fuente.IsDropDownOpen || !listaFuentes.IsMouseOver) return;
                    PrevisualizarElemento(listaFuentes.InputHitTest(Mouse.GetPosition(listaFuentes)) as DependencyObject);
                }))));
        }
        Ventana.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => {
            if (!fuente.IsDropDownOpen) return;
            buscarFuente.Focus();
            if (fuentesDisponibles.Any(opcion => opcion.Favorita)) desplazamientoFuentes.ScrollToTop();
        }));
    }

    private void FiltrarFuentes()
    {
        string consulta = buscarFuente.Text.Trim();
        var comparacion = CultureInfo.CurrentCulture.CompareInfo;
        ActualizarListaFuentes(() => {
            vistaFuentes.Filter = consulta.Length == 0 ? (Predicate<object>)null : elemento =>
                comparacion.IndexOf(((FuenteDisponible)elemento).Nombre, consulta,
                    CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        });
    }

    private void AlternarFuenteFavorita(object sender, RoutedEventArgs args)
    {
        var boton = args.OriginalSource as Button;
        var opcion = boton == null ? null : boton.Tag as FuenteDisponible;
        if (opcion == null) return;
        args.Handled = true;

        bool favorita = !opcion.Favorita;
        var actualizadas = new HashSet<string>(fuentesFavoritas, StringComparer.OrdinalIgnoreCase);
        if (favorita) actualizadas.Add(opcion.Nombre);
        else actualizadas.Remove(opcion.Nombre);
        try
        {
            using (var registro = Registry.CurrentUser.CreateSubKey(AparienciaReloj.ClaveRegistro))
                registro.SetValue(ValorFuentesFavoritas, actualizadas.OrderBy(nombre => nombre).ToArray(),
                    RegistryValueKind.MultiString);
        }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException)) throw;
            errorFuenteFavorita.Visibility = Visibility.Visible;
            return;
        }

        errorFuenteFavorita.Visibility = Visibility.Collapsed;
        fuentesFavoritas.Clear();
        fuentesFavoritas.UnionWith(actualizadas);
        ActualizarListaFuentes(() => {
            opcion.Marcar(favorita);
            vistaFuentes.Refresh();
        });
    }

    private void ActualizarListaFuentes(Action actualizar)
    {
        MostrarFuentePrevia(null);
        bool estabaSincronizando = sincronizando;
        sincronizando = true;
        try
        {
            actualizar();
            ReflejarFuenteSeleccionada();
            sinFuentes.Visibility = fuente.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Ventana.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => {
                if (fuente.IsDropDownOpen) desplazamientoFuentes.ScrollToTop();
            }));
        }
        finally
        {
            sincronizando = estabaSincronizando;
        }
    }

    private void ReflejarFuenteSeleccionada()
    {
        var elegida = fuentesDisponibles.FirstOrDefault(opcion => opcion.Nombre == apariencia.Fuente)
            ?? fuentesDisponibles.First(opcion => opcion.Nombre == AparienciaReloj.FuenteInicial);
        fuente.Tag = elegida.Nombre;
        fuente.SelectedItem = fuente.Items.Contains(elegida) ? elegida : null;
    }

    private void PrevisualizarElemento(DependencyObject origen)
    {
        var opcion = origen == null ? null : ItemsControl.ContainerFromElement(fuente, origen);
        MostrarFuentePrevia(opcion == null ? null : fuente.ItemContainerGenerator.ItemFromContainer(opcion) as FuenteDisponible);
    }

    private void MostrarFuentePrevia(FuenteDisponible familia)
    {
        if (fuenteEnVista == familia) return;
        fuenteEnVista = familia;
        previsualizarFuente(familia == null ? null : familia.Nombre);
    }

    private void Editar(Action cambio)
    {
        if (sincronizando) return;
        cambio();
        MostrarValores();
        aplicar(apariencia);
        ActualizarVistaPanel();
    }

    private void VincularColor(TextBox campo, Action<Color> guardar)
    {
        campo.TextChanged += (sender, args) => {
            if (sincronizando) return;
            Color color;
            if (AparienciaReloj.LeerHex(campo.Text, out color))
                Editar(() => guardar(color));
            else
                MostrarValores();
        };
    }

    private void VincularColorPanel(string nombre, string titulo, Func<Color> leer, Action<Color> guardar,
        Slider transparencia = null)
    {
        var campo = Campo<TextBox>(nombre + "Hex");
        VincularColor(campo, guardar);
        VincularSelector(nombre, campo, titulo, leer, transparencia);
        Campo<Button>("Tomar" + nombre).Click += (sender, args) => TomarColor(campo);
    }

    private void VincularSelector(string nombre, TextBox campo, string titulo, Func<Color> leer, Slider transparencia = null)
    {
        var muestra = Campo<Button>(nombre + "Muestra");
        AutomationProperties.SetName(muestra, "Abrir selector: " + titulo);
        muestra.Click += (sender, args) => AbrirSelector(campo, titulo, leer(), transparencia);
    }

    private void AbrirSelector(TextBox campo, string titulo, Color color, Slider transparencia)
    {
        if (selector != null) selector.Ventana.Close();
        if (cuentagotas != null) return;

        bool desdeSelector = false;
        SelectorColor editor = null;
        int? opacidadInicial = transparencia == null ? (int?)null : (int)transparencia.Value;
        editor = new SelectorColor(titulo, color, opacidadInicial, nuevo => {
            desdeSelector = true;
            try { campo.Text = AparienciaReloj.Hex(nuevo); }
            finally { desdeSelector = false; }
        }, valor => {
            if (transparencia == null) return;
            desdeSelector = true;
            try { transparencia.Value = valor; }
            finally { desdeSelector = false; }
        }, () => TomarColor(campo, editor.Ventana));

        TextChangedEventHandler cambioColor = (sender, args) => {
            Color actual;
            if (!desdeSelector && AparienciaReloj.LeerHex(campo.Text, out actual)) editor.RecibirColor(actual);
        };
        RoutedPropertyChangedEventHandler<double> cambioOpacidad = (sender, args) => {
            if (!desdeSelector) editor.RecibirOpacidad((int)args.NewValue);
        };
        campo.TextChanged += cambioColor;
        if (transparencia != null) transparencia.ValueChanged += cambioOpacidad;
        editor.Ventana.Closed += (sender, args) => {
            campo.TextChanged -= cambioColor;
            if (transparencia != null) transparencia.ValueChanged -= cambioOpacidad;
            if (selector == editor) selector = null;
        };
        selector = editor;
        editor.Ventana.Owner = Ventana;
        editor.Ventana.MaxHeight = Ventana.Height;
        editor.Ventana.Show();
    }

    private void ActualizarVistaPanel()
    {
        bool panelSeleccionado = pestanas.SelectedItem == pestanaPanel;
        Campo<Button>("Restablecer").Content = panelSeleccionado ? "Restablecer panel" : "Restablecer";
        mostrarVistaPanel(panelSeleccionado && Ventana.IsVisible);
    }

    internal void ActualizarEscalaDesdeReloj()
    {
        sincronizando = true;
        escala.Value = apariencia.Escala;
        MostrarNumero("EscalaPct", apariencia.Escala);
        sincronizando = false;
        ActualizarVistaPanel();
    }

    private void AplicarEstiloPanel(AparienciaPanel estilo)
    {
        Editar(() => {
            apariencia.Panel = estilo;
            SincronizarPanel();
        });
    }

    private void Estilo(AparienciaReloj estilo)
    {
        estilo.Escala = apariencia.Escala;
        estilo.EscalaVertical = apariencia.EscalaVertical;
        estilo.EscalaHorizontal = apariencia.EscalaHorizontal;
        estilo.Digitos = apariencia.Digitos;
        estilo.Estilo = apariencia.Estilo;
        estilo.Fuente = apariencia.Fuente;
        estilo.Grosor = apariencia.Grosor;
        estilo.Ancho = apariencia.Ancho;
        estilo.Panel = apariencia.Panel;
        apariencia = estilo;
        Sincronizar();
        aplicar(apariencia);
    }

    private void EstiloTipografico(AparienciaReloj.EstiloHora estilo, string familia, int peso, int alto, int ancho)
    {
        if (sincronizando) return;
        apariencia.Estilo = estilo;
        apariencia.Fuente = fuentesDisponibles.Any(opcion => opcion.Nombre == familia) ? familia : AparienciaReloj.FuenteInicial;
        apariencia.Grosor = peso;
        apariencia.Digitos = alto;
        apariencia.Ancho = ancho;
        SincronizarTipografia();
        MostrarValores();
        aplicar(apariencia);
    }

    private void TomarColor(TextBox campo, Window desde = null)
    {
        if (cuentagotas != null) return;
        cuentagotas = new CuentagotasPantalla(color => {
            cuentagotas = null;
            if (cerrada) return;
            if (color.HasValue) campo.Text = AparienciaReloj.Hex(color.Value);
            Ventana.Show();
            if (desde != null && selector != null && selector.Ventana == desde)
            {
                desde.Show();
                desde.Activate();
            }
            else
            {
                Ventana.Activate();
                campo.Focus();
            }
        });
        if (desde != null) desde.Hide();
        Ventana.Hide();
        cuentagotas.Show();
        cuentagotas.Activate();
    }

    private void Sincronizar()
    {
        sincronizando = true;
        escala.Value = apariencia.Escala;
        SincronizarTipografia();
        opacidad.Value = apariencia.Opacidad;
        mostrarFecha.IsChecked = apariencia.MostrarFecha;
        degradado.IsChecked = apariencia.TipoFondo == AparienciaReloj.Fondo.Degradado;
        liso.IsChecked = apariencia.TipoFondo == AparienciaReloj.Fondo.Liso;
        sinFondo.IsChecked = apariencia.TipoFondo == AparienciaReloj.Fondo.SinFondo;
        horaHex.Text = AparienciaReloj.Hex(apariencia.Hora);
        fechaHex.Text = AparienciaReloj.Hex(apariencia.Fecha);
        fondoHex.Text = AparienciaReloj.Hex(apariencia.ColorFondo);
        SincronizarPanel();
        sincronizando = false;
        MostrarValores();
    }

    private void SincronizarPanel()
    {
        bool yaSincronizando = sincronizando;
        sincronizando = true;
        var panel = apariencia.Panel;
        opacidadPanel.Value = panel.Opacidad;
        Campo<TextBox>("PanelFondoHex").Text = AparienciaReloj.Hex(panel.Fondo);
        Campo<TextBox>("PanelTarjetasHex").Text = AparienciaReloj.Hex(panel.Tarjetas);
        Campo<TextBox>("PanelTextoHex").Text = AparienciaReloj.Hex(panel.Texto);
        Campo<TextBox>("PanelAcentoHex").Text = AparienciaReloj.Hex(panel.Acento);
        sincronizando = yaSincronizando;
    }

    private void SincronizarTipografia()
    {
        bool yaSincronizando = sincronizando;
        sincronizando = true;
        digitos.Value = apariencia.Digitos;
        grosor.Value = apariencia.Grosor;
        ancho.Value = apariencia.Ancho;
        ReflejarFuenteSeleccionada();
        delgado.IsChecked = apariencia.Estilo == AparienciaReloj.EstiloHora.Delgado;
        flip.IsChecked = apariencia.Estilo == AparienciaReloj.EstiloHora.Flip;
        grueso.IsChecked = apariencia.Estilo == AparienciaReloj.EstiloHora.Grueso;
        sincronizando = yaSincronizando;
    }

    private void MostrarValores()
    {
        MostrarNumero("EscalaPct", apariencia.Escala);
        MostrarNumero("DigitosPct", apariencia.Digitos);
        MostrarNumero("GrosorValor", apariencia.Grosor, false);
        MostrarNumero("AnchoPct", apariencia.Ancho);
        MostrarNumero("OpacidadPct", apariencia.Opacidad);
        MostrarNumero("PanelOpacidadPct", apariencia.Panel.Opacidad);
        Campo<Button>("HoraMuestra").Background = new SolidColorBrush(apariencia.Hora);
        Campo<Button>("FechaMuestra").Background = new SolidColorBrush(apariencia.Fecha);
        Campo<Button>("FondoMuestra").Background = new SolidColorBrush(apariencia.ColorFondo);

        bool fondoVisible = apariencia.TipoFondo != AparienciaReloj.Fondo.SinFondo;
        Campo<StackPanel>("ControlesFondo").IsEnabled = fondoVisible;
        Campo<StackPanel>("ControlesFondo").Opacity = fondoVisible ? 1 : .48;
        Campo<StackPanel>("ColorFecha").IsEnabled = apariencia.MostrarFecha;
        Campo<StackPanel>("ColorFecha").Opacity = apariencia.MostrarFecha ? 1 : .48;

        MostrarValidacion("MensajeHex", Validar(horaHex) & Validar(fechaHex) & Validar(fondoHex));
        MostrarValidacion("MensajePanelHex",
            MostrarColorPanel("PanelFondo", apariencia.Panel.Fondo) &
            MostrarColorPanel("PanelTarjetas", apariencia.Panel.Tarjetas) &
            MostrarColorPanel("PanelTexto", apariencia.Panel.Texto) &
            MostrarColorPanel("PanelAcento", apariencia.Panel.Acento));
        string actual = apariencia.Panel.Serializar();
        MarcarEstilo("PanelOscuro", actual == PaletaOscura);
        MarcarEstilo("PanelClaro", actual == PaletaClara);
        MarcarEstilo("PanelCristal", actual == PaletaCristal);
    }

    private void MarcarEstilo(string nombre, bool activo)
    {
        var boton = Campo<Button>(nombre);
        boton.Background = activo ? EstiloActivo : EstiloInactivo;
        AutomationProperties.SetHelpText(boton, activo ? "Estilo activo" : "");
    }

    private bool MostrarColorPanel(string nombre, Color color)
    {
        Campo<Button>(nombre + "Muestra").Background = new SolidColorBrush(color);
        return Validar(Campo<TextBox>(nombre + "Hex"));
    }

    private void MostrarValidacion(string nombre, bool valido)
    {
        var mensaje = Campo<TextBlock>(nombre);
        mensaje.Text = valido ? "Colores hexadecimales como #A9CEFB o #FFF."
            : "Usa 3 o 6 dígitos hexadecimales. Se conserva el último color válido.";
        mensaje.Foreground = valido ? (Brush)Ventana.Resources["Muted"] : Brushes.PeachPuff;
    }

    private static bool Validar(TextBox campo)
    {
        Color color;
        bool valido = !campo.IsEnabled || AparienciaReloj.LeerHex(campo.Text, out color);
        campo.BorderBrush = valido ? new SolidColorBrush(Color.FromRgb(84, 90, 106)) : Brushes.PeachPuff;
        return valido;
    }

}
