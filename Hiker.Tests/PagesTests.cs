using Hiker.Pages;
using Hiker.Presenters;
using Hiker.Services;

namespace Hiker.Tests;

/// <summary>Las pantallas de verdad: mapa, Rutas, ficha de una ruta, Configuracion y Acerca de.</summary>
[Collection("Paginas")]
public sealed class PagesTests : PageHost
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Un camino en la latitud 40,0000: lo que pase a menos de 20 m se pega a el.</summary>
    private const string PathAt40 = """
        {"elements":[{"type":"way","geometry":[{"lat":40.0000,"lon":-3.010},{"lat":40.0000,"lon":-2.990}],"tags":{"highway":"path"}}]}
        """;

    private static Location P(double lat, double lon, double seconds = 0) =>
        new(lat, lon, 700) { Timestamp = T0.AddSeconds(seconds), Accuracy = 5 };

    private async Task<(HomePage Page, TestWebViewHandler Map)> HomeAsync()
    {
        var page = new HomePage();
        var map = AttachMap(page);
        await MapReady(map);
        Appear(page);
        await Settle();
        return (page, map);
    }

    private async Task RecordAsync(HomePage page, int points)
    {
        Click(page, "recordButton");
        await Until(() => Recorder.IsRecording, "grabando");
        for (var i = 0; i < points; i++)
            Recorder.Push(P(40.0001, -3.0 + i * 0.001, i * 10));
    }

    /// <summary>Escribe en el cuadro de texto del dialogo abierto.</summary>
    private static async Task Type(ContentPage page, string text)
    {
        await WaitDialog(page);
        Overlay(page)!.GetVisualTreeDescendants().OfType<Entry>().Single().Text = text;
    }

    // -----------------------------------------------------------------------
    // Mapa
    // -----------------------------------------------------------------------

    [Fact]
    public async Task El_mapa_carga_su_pagina_y_al_aparecer_arranca_el_GPS()
    {
        var (page, map) = await HomeAsync();

        var html = Assert.IsType<HtmlWebViewSource>(Named<WebView>(page, "mapWebView").Source).Html;
        Assert.Contains("centerOnLocation", html);
        Assert.Equal(L("GPS Tracker"), page.Title);
        Assert.Equal(L("Obteniendo ubicación..."), Named<Label>(page, "statusLabel").Text);
        Assert.Equal("ic_st_pause.png", ((FileImageSource)Named<Image>(page, "stateIcon").Source).File);
        Assert.Equal(1, Location.Starts);
        Assert.Contains("setHeadingUp(true);", map.Scripts);

        Disappear(page);
        await Settle();
        Assert.Equal(1, Location.Stops);
    }

    [Fact]
    public async Task Una_posicion_nueva_se_pinta_y_el_boton_centra_el_mapa()
    {
        var (page, map) = await HomeAsync();

        Location.Raise(P(40.1, -3.2));
        Assert.StartsWith("Lat 40", Named<Label>(page, "statusLabel").Text);
        Assert.Equal("ic_st_play.png", ((FileImageSource)Named<Image>(page, "stateIcon").Source).File);
        Assert.Contains(map.Scripts, s => s.StartsWith("updateLocation(40.1, -3.2"));

        Location.Current = P(40.2, -3.3);
        Click(page, "gpsButton");
        await Until(() => map.Scripts.Contains("centerOnLocation(40.2, -3.3, 16);"), "centrar");
    }

    [Fact]
    public async Task Grabar_ensena_la_barra_con_el_tiempo_y_parar_sin_puntos_la_quita()
    {
        var (page, _) = await HomeAsync();

        Click(page, "recordButton");
        await Until(() => Recorder.IsRecording, "grabando");

        Assert.False(Named<Button>(page, "recordButton").IsVisible);
        Assert.True(Named<VisualElement>(page, "recordBar").IsVisible);
        var timer = Assert.Single(Dispatcher.Timers);
        Assert.True(timer.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(1), timer.Interval);

        Recorder.Push(P(40, -3));   // el punto llega desde el servicio: la barra se pone al dia
        Assert.EndsWith("1 " + L("puntos"), Named<Label>(page, "recordDetailLabel").Text);
        Dispatcher.TickAll();
        Assert.Equal(L("Grabando la ruta"), Named<Label>(page, "recordTitleLabel").Text);

        Recorder.Discard();
        Click(page, "recordStopButton");
        await Until(() => !Recorder.IsRecording, "parado");
        Assert.True(Named<Button>(page, "recordButton").IsVisible);
        Assert.False(Named<VisualElement>(page, "recordBar").IsVisible);
        Assert.False(timer.IsRunning);
        Assert.Equal(["start Hiker " + L("Grabando la ruta"), "stop"], Tracking.Calls);

        // Segunda grabacion: se reutiliza el mismo reloj.
        Click(page, "recordButton");
        await Until(() => Recorder.IsRecording, "grabando otra vez");
        Assert.Single(Dispatcher.Timers);
        Assert.True(timer.IsRunning);
    }

    [Fact]
    public async Task Parar_con_puntos_pregunta_y_guarda_la_ruta_con_su_nombre()
    {
        var (page, _) = await HomeAsync();
        await RecordAsync(page, 3);

        Click(page, "recordStopButton");
        Assert.Contains(L("Ruta grabada"), await AnswerDialog(page, L("Guardar")));
        // Sin red no se puede ajustar al mapa: se avisa y se guarda tal cual.
        Assert.Contains(L("Ajustar la ruta"), await AnswerDialog(page, "OK"));
        await Type(page, "Paseo");
        await AnswerDialog(page, L("Guardar"));
        Assert.Contains("Paseo", await AnswerDialog(page, "OK"));

        var saved = Assert.Single(await Routes.GetAllRoutesAsync());
        Assert.Equal("Paseo", saved.routeName);
    }

    [Fact]
    public async Task Ajustar_al_mapa_ensena_las_dos_versiones_y_se_queda_la_elegida()
    {
        Overpass = PathAt40;
        var (page, map) = await HomeAsync();
        await RecordAsync(page, 3);

        Click(page, "recordStopButton");
        await AnswerDialog(page, L("Guardar"));
        await Until(() => Named<Button>(page, "compareSaveButton").IsVisible, "la comparacion");

        Assert.True(Named<VisualElement>(page, "compareBar").IsVisible);
        Assert.True(Named<Button>(page, "compareSwapButton").IsVisible);
        Assert.Equal(L("En rojo: ruta ajustada"), Named<Label>(page, "compareTitleLabel").Text);

        Click(page, "compareSwapButton");
        await Until(() => Named<Label>(page, "compareTitleLabel").Text == L("En rojo: ruta grabada"), "cambiar de version");
        Assert.Contains("3", Named<Label>(page, "compareDetailLabel").Text);

        Click(page, "compareSaveButton");
        await Type(page, "Grabada");
        Assert.False(Named<VisualElement>(page, "compareBar").IsVisible);
        Assert.Contains(map.Scripts, s => s == "clearAltRoute();");
        await AnswerDialog(page, L("Cancelar"));
        Assert.Empty(await Routes.GetAllRoutesAsync());
    }

    [Fact]
    public async Task Una_ruta_abierta_desde_Rutas_se_sigue_en_el_mapa()
    {
        await Routes.SaveRouteAsync([P(40, -3), P(40.001, -3, 60), P(40.002, -3, 120)], "Vuelta");
        RouteService.PendingRouteToLoad = "Vuelta";
        Location.LastKnown = P(40.05, -3);   // lejos de la ruta: fuera de ella

        var (page, map) = await HomeAsync();

        Assert.Contains(map.Scripts, s => s.StartsWith("drawRoute([[40,-3]"));
        Assert.True(Named<VisualElement>(page, "followBar").IsVisible);
        Assert.False(string.IsNullOrEmpty(Named<Label>(page, "followTitleLabel").Text));
        Assert.Equal(Application.Current!.Resources["Danger"], Named<BoxView>(page, "followStateDot").Color);

        Location.Raise(P(40.001, -3));   // ya en la ruta
        Assert.Equal(Application.Current!.Resources["Success"], Named<BoxView>(page, "followStateDot").Color);
        Assert.False(string.IsNullOrEmpty(Named<Label>(page, "followDetailLabel").Text));

        Click(page, "followStopButton");
        Assert.False(Named<VisualElement>(page, "followBar").IsVisible);
    }

    // -----------------------------------------------------------------------
    // Rutas y ficha de una ruta
    // -----------------------------------------------------------------------

    private async Task<(AppShell Shell, RoutesPage Page)> RoutesAsync()
    {
        var shell = OpenApp();
        await shell.GoToAsync("//RoutesPage");
        await Until(() => shell.CurrentPage is RoutesPage, "Rutas");
        var page = (RoutesPage)shell.CurrentPage;
        await Until(() => page.Title == L("Rutas Guardadas"), "Rutas aparecida");
        return (shell, page);
    }

    [Fact]
    public async Task Rutas_lista_las_guardadas_con_sus_textos()
    {
        await Routes.SaveRouteAsync([P(40, -3, 0), P(40.009, -3, 900)], "Subida");
        var (_, page) = await RoutesAsync();
        await Until(() => page.Routes.Count == 1, "la lista");

        Assert.Equal(L("Gestión de Rutas"), Named<Label>(page, "headerLabel").Text);
        Assert.Equal(L("Cargar GPX"), Named<Button>(page, "loadGpxButton").Text);
        Assert.Equal(L("Actualizar"), Named<Button>(page, "refreshButton").Text);
        Assert.Same(page.Routes, Named<CollectionView>(page, "routesCollectionView").ItemsSource);
        Assert.Equal("Subida", page.Routes[0].Name);

        await Routes.SaveRouteAsync([P(41, -3, 0), P(41.001, -3, 60)], "Otra");
        Click(page, "refreshButton");
        await Until(() => page.Routes.Count == 2, "la lista recargada");
    }

    [Fact]
    public async Task Abrir_una_ruta_la_lleva_al_mapa()
    {
        await Routes.SaveRouteAsync([P(40, -3, 0), P(40.001, -3, 60)], "Corta");
        var (shell, page) = await RoutesAsync();
        await Until(() => page.Routes.Count == 1, "la lista");

        page.LoadRouteCommand.Execute(page.Routes[0]);

        await Until(() => shell.CurrentPage is HomePage, "el mapa");
        await Until(() => RouteService.PendingRouteToLoad is null, "la ruta cargada en el mapa");
        await Until(() => Map!.Scripts.Any(s => s.StartsWith("drawRoute(")), "la ruta pintada");
    }

    [Fact]
    public async Task Borrar_una_ruta_pregunta_antes()
    {
        await Routes.SaveRouteAsync([P(40, -3, 0), P(40.001, -3, 60)], "Sobra");
        var (_, page) = await RoutesAsync();
        await Until(() => page.Routes.Count == 1, "la lista");

        page.DeleteRouteCommand.Execute(page.Routes[0]);
        Assert.Contains("Sobra", await AnswerDialog(page, L("Sí")));

        await Until(() => page.Routes.Count == 0, "borrada");
        Assert.Empty(await Routes.GetAllRoutesAsync());
    }

    [Fact]
    public async Task La_ficha_de_una_ruta_ensena_sus_datos_y_la_abre_en_el_mapa()
    {
        await Routes.SaveRouteAsync([P(40, -3, 0), P(40.009, -3, 900), P(40.018, -3, 1800)], "Larga");
        var (shell, page) = await RoutesAsync();
        await Until(() => page.Routes.Count == 1, "la lista");

        page.InfoRouteCommand.Execute(page.Routes[0]);
        await Until(() => shell.CurrentPage is RouteInfoPage, "la ficha");
        var info = (RouteInfoPage)shell.CurrentPage;
        var presenter = Assert.IsType<RouteInfoPresenter>(info.BindingContext);
        Assert.Equal("Larga", Named<Label>(info, "nameLabel").Text);
        Assert.Equal(L("Distancia"), Named<Label>(info, "distanceTitle").Text);

        Load(info);
        await Until(() => Named<Label>(info, "distanceValue").Text is { Length: > 0 }, "los datos");
        Assert.Equal(presenter.DistanceValue, Named<Label>(info, "distanceValue").Text);
        Assert.Same(presenter.Profile, Named<GraphicsView>(info, "profileView").Drawable);

        Click(info, "showOnMapButton");
        await Until(() => shell.CurrentPage is HomePage, "el mapa");
    }

    [Fact]
    public async Task Cargar_GPX_pide_el_fichero_y_cancelar_no_hace_nada()
    {
        var (_, page) = await RoutesAsync();
        Essentials.PickedFile = null;

        Click(page, "loadGpxButton");

        await Until(() => Essentials.PickerTitle == L("Seleccionar archivo GPX"), "el selector");
        await Settle();
        Assert.Null(Overlay(page));
        Assert.Empty(page.Routes);
    }

    [Fact]
    public async Task Cargar_GPX_que_no_se_puede_leer_lo_avisa()
    {
        // Fuera del movil FileResult no sabe abrir el fichero: es el caso de un fichero ilegible.
        // Importar un GPX de verdad lo prueban las del presentador (ScreensTests).
        var (_, page) = await RoutesAsync();
        Essentials.PickedFile = Path.Combine(AppContext.BaseDirectory, "Ruta_Cortijo.gpx");

        Click(page, "loadGpxButton");

        Assert.StartsWith(L("Error") + " | " + string.Format(L("Error cargando el GPX: {0}"), ""), await AnswerDialog(page, "OK"));
        Assert.Empty(page.Routes);
    }

    // -----------------------------------------------------------------------
    // Configuracion y Acerca de
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Configuracion_cambia_el_idioma_y_retraduce_el_menu()
    {
        var shell = OpenApp();
        await shell.GoToAsync("//SettingsPage");
        await Until(() => shell.CurrentPage is SettingsPage { BindingContext: not null }, "Configuracion");
        var page = (SettingsPage)shell.CurrentPage;
        var spanish = Named<Button>(page, "spanishButton");
        var english = Named<Button>(page, "englishButton");
        Assert.Equal(Colors.White, spanish.TextColor);
        Assert.Equal(1, english.BorderWidth);
        Assert.Equal("Idioma", Named<Label>(page, "languageTitleLabel").Text);

        Click(page, "englishButton");

        Assert.Equal("en", Translations.GetCurrentLanguage());
        Assert.Equal(Colors.White, english.TextColor);
        Assert.Equal(0, english.BorderWidth);
        Assert.Equal(Colors.Transparent, spanish.BackgroundColor);
        Assert.Equal("Routes", Named<Label>(shell, "RoutesLabel").Text);
        Assert.Equal("Language", Named<Label>(page, "languageTitleLabel").Text);

        Click(page, "spanishButton");
        Assert.Equal("es", Translations.GetCurrentLanguage());
        Assert.Equal("Rutas", Named<Label>(shell, "RoutesLabel").Text);

        Appear(page);   // al volver a la pantalla se reutiliza su presentador
        Assert.Equal(Colors.White, spanish.TextColor);
    }

    [Fact]
    public async Task Acerca_de_ensena_la_version_cambia_el_idioma_y_abre_el_correo()
    {
        var shell = OpenApp();
        await shell.GoToAsync("//AboutPage");
        await Until(() => shell.CurrentPage is AboutPage { BindingContext: not null }, "Acerca de");
        var page = (AboutPage)shell.CurrentPage;
        var primary = Application.Current!.Resources["PrimaryButton"];
        var outline = Application.Current!.Resources["OutlineButton"];

        Assert.Equal(L("Versión") + " 2026.10.25.0", Named<Label>(page, "VersionLabel").Text);
        Assert.Same(primary, Named<Button>(page, "SpanishButton").Style);
        Assert.Same(outline, Named<Button>(page, "EnglishButton").Style);

        Click(page, "EnglishButton");
        Assert.Equal("en", Translations.GetCurrentLanguage());
        Assert.Same(primary, Named<Button>(page, "EnglishButton").Style);
        Assert.Equal("About", Named<Label>(shell, "AboutLabel").Text);

        Click(page, "SpanishButton");
        Assert.Same(primary, Named<Button>(page, "SpanishButton").Style);

        Invoke(page, "OnContactClicked", page, EventArgs.Empty);
        await Until(() => Essentials.Opened.Count == 1, "el correo");
        Assert.StartsWith("mailto:" + AboutPresenter.ContactEmail, Essentials.Opened[0]);
    }

    [Fact]
    public async Task Sin_cliente_de_correo_Acerca_de_lo_dice()
    {
        Essentials.OpenThrows = new InvalidOperationException("sin correo");
        var shell = OpenApp();
        await shell.GoToAsync("//AboutPage");
        await Until(() => shell.CurrentPage is AboutPage { BindingContext: not null }, "Acerca de");
        var page = (AboutPage)shell.CurrentPage;

        Invoke(page, "OnContactClicked", page, EventArgs.Empty);

        Assert.Contains("sin correo", await AnswerDialog(page, "OK"));
    }

    [Fact]
    public async Task Lo_que_llega_de_otro_hilo_se_pinta_en_el_de_la_interfaz()
    {
        var queue = new QueueDispatcher();
        var ran = new List<string>();
        var ui = new MauiUiThread(queue);

        await Task.Run(() => ui.Post(() => { ran.Add("gps"); return Task.CompletedTask; }));

        Assert.Empty(ran);          // desde otro hilo, a la cola del hilo de la interfaz
        queue.RunAll();
        Assert.Equal(["gps"], ran);

        queue.Required = false;     // ya en el hilo de la interfaz: en el acto
        ui.Post(() => { ran.Add("brujula"); return Task.CompletedTask; });
        Assert.Equal(["gps", "brujula"], ran);
    }

    private sealed class QueueDispatcher : IDispatcher
    {
        private readonly Queue<Action> _queue = new();
        public bool Required { get; set; } = true;
        public bool IsDispatchRequired => Required;
        public bool Dispatch(Action action) { _queue.Enqueue(action); return true; }
        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
        public IDispatcherTimer CreateTimer() => new TestTimer();
        public void RunAll() { while (_queue.TryDequeue(out var a)) a(); }
    }

    [Fact]
    public async Task Los_enlaces_web_van_al_navegador_y_el_correo_al_lanzador()
    {
        var links = new MauiLinkOpener();
        await links.OpenAsync("https://example.org/hiker");
        await links.OpenAsync("MAILTO:a@b.c");

        Assert.Equal(["https://example.org/hiker", "mailto:a@b.c"], Essentials.Opened.Select(o => o.ToLowerInvariant()));
    }
}
