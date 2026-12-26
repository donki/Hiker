using System.Reflection;
using Hiker.Pages;
using Hiker.Services;

namespace Hiker.Tests;

/// <summary>El menu lateral (Shell), la ventana de la App y el arranque de MAUI.</summary>
[Collection("Paginas")]
public sealed class ShellTests : PageHost
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private static TappedEventArgs Tapped => new(null);

    private static async Task Tap(AppShell shell, string handler)
    {
        Invoke(shell, handler, shell, Tapped);
        await Settle();
    }

    private static async Task GoTo<T>(AppShell shell, string route) where T : Page
    {
        await shell.GoToAsync(route);
        await Until(() => shell.CurrentPage is T, typeof(T).Name);
    }

    [Fact]
    public void El_menu_sale_en_el_idioma_elegido_y_con_la_version()
    {
        var shell = OpenApp();

        Assert.Equal("v2026.10.25.0", Named<Label>(shell, "VersionLabel").Text);
        Assert.Equal(L("Mapa"), Named<Label>(shell, "MapLabel").Text);
        Assert.Equal(L("Grabar"), Named<Label>(shell, "RecordLabel").Text);
        Assert.Equal(L("Parar"), Named<Label>(shell, "StopRecordLabel").Text);
        Assert.Equal(L("Seguir: Sí"), Named<Label>(shell, "FollowLabel").Text);
        Assert.Equal(L("Rumbo: Sí"), Named<Label>(shell, "HeadingLabel").Text);
        Assert.Equal(L("Guardar"), Named<Label>(shell, "SaveLabel").Text);
        Assert.Equal(L("Borrar"), Named<Label>(shell, "ClearLabel").Text);
        Assert.Equal("Rutas", Named<Label>(shell, "RoutesLabel").Text);
        Assert.Equal(L("Configuración"), Named<Label>(shell, "SettingsLabel").Text);
        Assert.Equal(L("Acerca de"), Named<Label>(shell, "AboutLabel").Text);

        Translations.SetLanguage("en");
        shell.ApplyTranslations();

        Assert.Equal("Routes", Named<Label>(shell, "RoutesLabel").Text);
        Assert.Equal(L("Acerca de"), Named<Label>(shell, "AboutLabel").Text);
        Assert.NotEqual("Acerca de", Named<Label>(shell, "AboutLabel").Text);
    }

    [Fact]
    public async Task Gps_despliega_y_pliega_el_submenu()
    {
        var shell = OpenApp();
        var submenu = Named<VisualElement>(shell, "GpsSubmenu");
        Assert.False(submenu.IsVisible);

        await Tap(shell, "OnGpsTapped");
        Assert.True(submenu.IsVisible);
        Assert.Equal("▾", Named<Label>(shell, "GpsChevron").Text);

        await Tap(shell, "OnGpsTapped");
        Assert.False(submenu.IsVisible);
        Assert.Equal("▸", Named<Label>(shell, "GpsChevron").Text);
    }

    [Theory]
    [InlineData("OnRoutesTapped", typeof(RoutesPage))]
    [InlineData("OnSettingsTapped", typeof(SettingsPage))]
    [InlineData("OnAboutTapped", typeof(AboutPage))]
    public async Task Cada_entrada_del_menu_navega_y_cierra_el_menu(string handler, Type page)
    {
        var shell = OpenApp();
        shell.FlyoutIsPresented = true;

        await Tap(shell, handler);
        await Until(() => shell.CurrentPage?.GetType() == page, page.Name);
        await Until(() => !shell.FlyoutIsPresented, "menu cerrado");

        // «Mapa» vuelve a la pantalla principal sin hacer nada mas.
        await Tap(shell, "OnActionMap");
        await Until(() => shell.CurrentPage is HomePage, "mapa");
        Assert.Empty(Tracking.Calls);
    }

    [Fact]
    public async Task Grabar_desde_otra_pantalla_vuelve_al_mapa_y_graba_y_parar_la_para()
    {
        var shell = OpenApp();
        await MapReady(Map!);
        await GoTo<SettingsPage>(shell, "//SettingsPage");
        shell.FlyoutIsPresented = true;

        await Tap(shell, "OnActionPlay");
        await Until(() => Tracking.Calls.Count == 1, "el servicio arrancado");

        Assert.IsType<HomePage>(shell.CurrentPage);
        Assert.False(shell.FlyoutIsPresented);
        Assert.Equal("start Hiker " + L("Grabando la ruta"), Tracking.Calls[0]);
        Assert.True(Recorder.IsRecording);

        await Tap(shell, "OnActionStop");
        await Until(() => Tracking.Calls.Count == 2, "el servicio parado");
        Assert.Equal("stop", Tracking.Calls[1]);
        Assert.False(Recorder.IsRecording);
    }

    [Fact]
    public async Task Guardar_sin_ruta_avisa_y_borrar_limpia_el_mapa()
    {
        var shell = OpenApp();
        await MapReady(Map!);
        var home = (HomePage)shell.CurrentPage;

        await Tap(shell, "OnActionSave");
        Assert.Contains(L("No hay datos de ruta para guardar"), await AnswerDialog(home, "OK"));

        await Tap(shell, "OnActionClear");
        await Until(() => Map!.Scripts.Contains("clearRoute();"), "borrar el trazado");
    }

    [Fact]
    public async Task Seguir_y_Rumbo_cambian_su_texto_y_se_lo_dicen_al_mapa()
    {
        var shell = OpenApp();
        await MapReady(Map!);
        await GoTo<AboutPage>(shell, "//AboutPage");

        await Tap(shell, "OnActionFollow");
        await Until(() => Map!.Scripts.Contains("setFollow(false);"), "seguir apagado");
        Assert.Equal(L("Seguir: No"), Named<Label>(shell, "FollowLabel").Text);
        Assert.IsType<HomePage>(shell.CurrentPage);

        await Tap(shell, "OnActionHeading");
        await Until(() => Map!.Scripts.Contains("setHeadingUp(false);"), "rumbo apagado");
        Assert.Equal(L("Rumbo: No"), Named<Label>(shell, "HeadingLabel").Text);

        await Tap(shell, "OnActionFollow");
        await Until(() => Map!.Scripts.Contains("setFollow(true);"), "seguir encendido");
        Assert.Equal(L("Seguir: Sí"), Named<Label>(shell, "FollowLabel").Text);
    }

    [Fact]
    public async Task Los_botones_del_mapa_cambian_Seguir_y_Rumbo_y_el_menu_dice_lo_mismo()
    {
        var shell = OpenApp();
        await MapReady(Map!);
        var home = (HomePage)shell.CurrentPage;
        var on = Application.Current!.Resources["Primary"];
        Assert.Equal(on, Named<Border>(home, "followModeCircle").BackgroundColor);

        Click(home, "followModeButton");
        Assert.Contains("setFollow(false);", Map!.Scripts);
        Assert.NotEqual(on, Named<Border>(home, "followModeCircle").BackgroundColor);
        Assert.Equal(L("Seguir: No"), Named<Label>(shell, "FollowLabel").Text);
        Assert.Equal(L("Rumbo: Sí"), Named<Label>(shell, "HeadingLabel").Text);

        Click(home, "headingModeButton");
        Assert.Contains("setHeadingUp(false);", Map.Scripts);
        Assert.Equal(L("Rumbo: No"), SemanticProperties.GetDescription(Named<Button>(home, "headingModeButton")));
        Assert.Equal(L("Rumbo: No"), Named<Label>(shell, "HeadingLabel").Text);

        // Y al reves: desde el menu, el boton del mapa se vuelve a encender.
        await Tap(shell, "OnActionFollow");
        await Until(() => Map.Scripts.Contains("setFollow(true);"), "seguir encendido");
        Assert.Equal(on, Named<Border>(home, "followModeCircle").BackgroundColor);
    }

    [Theory]
    [InlineData("OnInfoMap", "Mapa")]
    [InlineData("OnInfoPlay", "Grabar")]
    [InlineData("OnInfoStop", "Parar")]
    [InlineData("OnInfoSave", "Guardar")]
    [InlineData("OnInfoClear", "Borrar")]
    [InlineData("OnInfoFollow", "Seguir")]
    [InlineData("OnInfoHeading", "Rumbo")]
    public async Task Los_iconos_de_informacion_explican_cada_accion(string handler, string title)
    {
        var shell = OpenApp();
        await MapReady(Map!);
        shell.FlyoutIsPresented = true;

        await Tap(shell, handler);

        Assert.False(shell.FlyoutIsPresented);
        Assert.StartsWith(L(title) + " | ", await AnswerDialog((ContentPage)shell.CurrentPage, L("Entendido")));
        await Until(() => Overlay((ContentPage)shell.CurrentPage) is null, "el dialogo cerrado");
    }

    [Fact]
    public void Informacion_sin_pantalla_no_hace_nada()
    {
        var shell = new AppShell();
        Invoke(shell, "OnInfoMap", shell, Tapped);
        Assert.Null(shell.CurrentPage);
    }

    private static bool Back(AppShell shell) => (bool)Invoke(shell, "OnBackButtonPressed")!;

    [Fact]
    public void Atras_cierra_primero_el_menu_lateral()
    {
        var shell = OpenApp();
        shell.FlyoutIsPresented = true;

        Assert.True(Back(shell));
        Assert.False(shell.FlyoutIsPresented);
    }

    [Fact]
    public async Task Atras_cierra_el_dialogo_abierto_como_tocar_fuera()
    {
        var shell = OpenApp();
        await MapReady(Map!);
        var home = (HomePage)shell.CurrentPage;
        var answer = SocShared.ModernDialog.AlertAsync(home, "Aviso", "Texto", "Si", "No");
        await WaitDialog(home);

        Assert.True(Back(shell));

        Assert.False(await answer);
        Assert.Null(Overlay(home));
    }

    [Fact]
    public async Task Atras_no_cierra_la_pregunta_de_guardar_la_ruta()
    {
        var shell = OpenApp();
        await MapReady(Map!);
        var home = (HomePage)shell.CurrentPage;
        home.RunMapAction("play");
        await Until(() => Recorder.IsRecording, "grabando");
        Recorder.Push(new Location(40, -3, 700) { Timestamp = T0, Accuracy = 5 });
        Recorder.Push(new Location(40.001, -3, 700) { Timestamp = T0.AddSeconds(10), Accuracy = 5 });
        home.RunMapAction("stop");
        await WaitDialog(home);
        Assert.True(home.IsKeepOrDiscardOpen);

        Assert.True(Back(shell));
        Assert.NotNull(Overlay(home));   // la pregunta sigue: atras no tira la ruta

        await AnswerDialog(home, L("Descartar"));
        Assert.False(home.IsKeepOrDiscardOpen);
        Assert.Equal(0, Recorder.PointCount);
    }

    [Fact]
    public async Task Atras_en_otra_pantalla_vuelve_al_mapa_y_en_el_mapa_oculta_la_app()
    {
        var shell = OpenApp();
        await GoTo<RoutesPage>(shell, "//RoutesPage");

        Assert.True(Back(shell));
        await Until(() => shell.CurrentPage is HomePage, "vuelta al mapa");

        Assert.True(Back(shell));   // en el mapa: se oculta (en Android, MoveTaskToBack)
        Assert.IsType<HomePage>(shell.CurrentPage);
    }

    [Fact]
    public async Task Atras_en_la_ficha_de_una_ruta_vuelve_a_Rutas()
    {
        var shell = OpenApp();
        await GoTo<RoutesPage>(shell, "//RoutesPage");
        var routes = shell.CurrentPage;
        await routes.Navigation.PushAsync(new RouteInfoPage("Ninguna", Routes, Translations));
        Assert.IsType<RouteInfoPage>(shell.CurrentPage);

        Back(shell);

        await Until(() => shell.CurrentPage == routes, "vuelta a Rutas");
    }

    [Fact]
    public void Cerrar_un_dialogo_que_no_es_de_ModernDialog_no_revienta()
    {
        // Un velo sin su BoxView: no hay a quien mandarle el toque y atras no se lleva nada por delante.
        var method = typeof(AppShell).GetMethod("DismissDialog", BindingFlags.Static | BindingFlags.NonPublic)!;
        method.Invoke(null, [new Grid { StyleId = "__modernDialogOverlay" }]);
        method.Invoke(null, [null]);
    }

    [Fact]
    public void La_app_crea_su_ventana_con_el_menu_y_rehidrata_los_ajustes()
    {
        Preferences.Values["AppSettings"] = "{\"Language\":\"en\"}";

        var window = (Window)typeof(App).GetMethod("CreateWindow", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(Application.Current, [null])!;

        Assert.Equal("Hiker", window.Title);
        Assert.IsType<AppShell>(window.Page);
        Assert.Equal("en", Settings.GetSetting("Language"));
    }

    [Fact]
    public void El_arranque_registra_los_servicios_y_las_pantallas()
    {
        var app = MauiProgram.CreateMauiApp();
        try
        {
            var services = app.Services;
            Assert.NotNull(services.GetService<SettingsService>());
            Assert.NotNull(services.GetService<TranslationService>());
            Assert.NotNull(services.GetService<TrackRecorder>());
            Assert.NotNull(services.GetService<UpdateService>());
            Assert.IsType<MauiLinkOpener>(services.GetService<ILinkOpener>());
            // En el binario sin plataforma no hay servicio en primer plano ni ajustes de bateria.
            Assert.IsType<NoTrackingService>(services.GetService<ITrackingService>());
            Assert.Null(services.GetService<IBatterySettings>());
            Assert.NotNull(services.GetService<SettingsPage>());
            Assert.NotNull(services.GetService<AboutPage>());
            Assert.NotNull(services.GetService<RoutesPage>());
        }
        finally
        {
            (app as IDisposable)?.Dispose();
        }
    }
}
