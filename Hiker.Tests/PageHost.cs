using System.Globalization;
using System.Reflection;
using Hiker.Pages;
using Hiker.Presenters;
using Hiker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Storage;

namespace Hiker.Tests;

[CollectionDefinition("Paginas", DisableParallelization = true)]
public sealed class PaginasCollection;

/// <summary>
/// Las pantallas de verdad (XAML compilado y code-behind) sin plataforma debajo: la App con sus
/// estilos, los servicios (los reales de la logica y dobles de lo que es del movil) en
/// <see cref="IPlatformApplication.Current"/>, un Dispatcher que ejecuta en el acto y dobles de lo
/// que MAUI Essentials no tiene fuera del movil (version, enlaces, selector de ficheros, plataforma).
/// Las pruebas pulsan los controles como lo haria el usuario.
/// </summary>
public abstract class PageHost : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

    protected readonly SettingsService Settings = new();
    protected readonly TranslationService Translations;
    protected readonly RouteService Routes;
    protected readonly GpsFilterService Filter;
    protected readonly TrackRecorder Recorder;
    private protected readonly FakeLocationSource Location = new();
    private protected readonly FakeCompass Compass = new() { IsSupported = false };
    private protected readonly FakeTracking Tracking = new();
    private protected readonly FakeBattery Battery = new() { Ignored = true };
    private protected readonly FakePreferences Prefs = new();
    private protected readonly FakeLinks Links = new();
    private protected readonly TestDispatcher Dispatcher = new();
    private protected readonly EssentialsFakes Essentials = new();
    protected readonly IServiceProvider Services;

    protected PageHost()
    {
        FileSystem.AppDataDirectory = Path.Combine(Path.GetTempPath(), $"hiker-pages-{Guid.NewGuid():N}");
        Directory.CreateDirectory(FileSystem.AppDataDirectory);
        Preferences.Values.Clear();
        HomePresenter.ResetSession();
        RouteService.PendingRouteToLoad = null;
        CultureInfo.CurrentCulture = new CultureInfo("es-ES");

        // Sin filtros: lo que se empuja al grabador es lo que se graba.
        Settings.AppSettings.KalmanFilterEnabled = false;
        Settings.AppSettings.AverageFilterEnabled = false;
        Settings.AppSettings.SpeedFilterEnabled = false;
        Settings.AppSettings.AccuracyFilterEnabled = false;
        Translations = new TranslationService(Settings);
        Translations.SetLanguage("es");
        Routes = new RouteService(Settings);
        Filter = new GpsFilterService(Settings);
        Recorder = new TrackRecorder(Filter);

        Services = new ServiceCollection()
            .AddSingleton(Settings)
            .AddSingleton(Translations)
            .AddSingleton(Routes)
            .AddSingleton(Filter)
            .AddSingleton(Recorder)
            .AddSingleton<ILocationSource>(Location)
            .AddSingleton<ICompass>(Compass)
            .AddSingleton<ITrackingService>(Tracking)
            .AddSingleton<IBatterySettings>(Battery)
            .AddSingleton<IPreferences>(Prefs)
            .AddSingleton<ILinkOpener>(Links)
            .AddSingleton(new MapMatchService(new HttpClient(new StubHandler(() => Overpass))))
            // Sin red: el manifiesto dice siempre la version instalada.
            .AddSingleton(new UpdateService(Translations, Links, () => Task.FromResult("{\"version\":\"2026.10.25.0\"}"), () => "2026.10.25.0"))
            .BuildServiceProvider();

        Essentials.Install();
        DispatcherProvider.SetCurrent(new TestDispatcherProvider(Dispatcher));
        Application.Current = new App();
        IPlatformApplication.Current = new TestPlatformApplication(Services, Application.Current);

        // Las animaciones (dialogos) buscan su gestor en la App: uno real, mil veces mas rapido.
        var handler = new TestAppHandler();
        handler.SetMauiContext(Context);
        Application.Current.Handler = handler;
    }

    /// <summary>Contexto con el gestor de animaciones (para la App y los manejadores de prueba).</summary>
    protected static readonly MauiContext Context = new(new ServiceCollection()
        .AddSingleton<Microsoft.Maui.Animations.IAnimationManager>(
            new Microsoft.Maui.Animations.AnimationManager(new Microsoft.Maui.Animations.Ticker()) { SpeedModifier = 1000 })
        .BuildServiceProvider());

    protected string L(string phrase) => Translations.Translate(phrase);

    /// <summary>Respuesta de Overpass al ajustar una ruta al mapa (JSON); null = sin red.</summary>
    protected string? Overpass { get; set; }

    /// <summary>El WebView del mapa de la pantalla principal que crea <see cref="OpenApp"/>.</summary>
    protected TestWebViewHandler? Map { get; private set; }

    /// <summary>
    /// La app abierta: la ventana que crea la App con su Shell y las cuatro pantallas ya creadas
    /// (sin plataforma, el Shell no las crea solo al navegar).
    /// </summary>
    protected AppShell OpenApp()
    {
        var window = (Window)((IApplication)Application.Current!).CreateWindow(null);
        var handler = new TestWindowHandler();
        handler.SetMauiContext(Context);
        window.Handler = handler;
        var shell = (AppShell)window.Page!;
        foreach (var content in shell.Items.SelectMany(i => i.Items).SelectMany(s => s.Items))
        {
            if (((IShellContentController)content).GetOrCreateContent() is HomePage home)
                Map = AttachMap(home);
        }
        return shell;
    }

    /// <summary>Espera a que el mapa de la pantalla haya terminado de arrancar.</summary>
    protected static Task MapReady(TestWebViewHandler map) =>
        Until(() => map.Scripts.Any(s => s.StartsWith("setHeadingUp(")), "el mapa listo");

    /// <summary>
    /// Le pone al mapa de la pantalla un WebView de prueba que dice «listo» a la primera. Hay que
    /// llamarlo nada mas crear la pagina: la primera pregunta al mapa sale a los 150 ms.
    /// </summary>
    protected static TestWebViewHandler AttachMap(HomePage page)
    {
        var handler = new TestWebViewHandler();
        handler.SetMauiContext(Context);
        Named<WebView>(page, "mapWebView").Handler = handler;
        return handler;
    }

    /// <summary>Un control de la pagina por su x:Name.</summary>
    protected static T Named<T>(Element page, string name) where T : class =>
        page.FindByName(name) as T ?? throw new InvalidOperationException($"No hay {typeof(T).Name} '{name}'.");

    /// <summary>Pulsa un boton como el usuario: dispara su Clicked.</summary>
    protected static void Click(Element page, string name)
    {
        switch (page.FindByName(name))
        {
            case Button b: ((IButtonController)b).SendClicked(); break;
            case ImageButton i: ((IButtonController)i).SendClicked(); break;
            default: throw new InvalidOperationException($"'{name}' no es un boton.");
        }
    }

    /// <summary>Llama a un metodo no publico (manejadores de toques, OnAppearing, atras).</summary>
    protected static object? Invoke(object target, string method, params object?[] args)
    {
        for (var type = target.GetType(); type is not null; type = type.BaseType)
        {
            var m = type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
            if (m is not null)
                return m.Invoke(target, args);
        }
        throw new MissingMethodException(target.GetType().Name, method);
    }

    /// <summary>La pagina «aparece» o «desaparece» como al navegar.</summary>
    protected static void Appear(Page page) => Invoke(page, "OnAppearing");
    protected static void Disappear(Page page) => Invoke(page, "OnDisappearing");

    /// <summary>Lanza el evento Loaded de la pagina.</summary>
    protected static void Load(VisualElement element) =>
        typeof(VisualElement).GetMethod("SendLoaded", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!.Invoke(element, null);

    /// <summary>Toca el elemento: dispara su primer TapGestureRecognizer.</summary>
    protected static void Tap(View view)
    {
        var tap = view.GestureRecognizers.OfType<TapGestureRecognizer>().First();
        var send = typeof(TapGestureRecognizer).GetMethod("SendTapped", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        var args = new object?[send.GetParameters().Length];
        args[0] = view;
        send.Invoke(tap, args);
    }

    /// <summary>Contesta el dialogo abierto en la pagina pulsando el boton con ese texto. Devuelve sus textos.</summary>
    protected static async Task<string> AnswerDialog(ContentPage page, string option)
    {
        for (var i = 0; i < 200; i++)
        {
            var overlay = Overlay(page);
            if (overlay?.GetVisualTreeDescendants().OfType<Button>().FirstOrDefault(b => b.Text == option) is { } button)
            {
                var text = DialogText(overlay);
                ((IButtonController)button).SendClicked();
                await Settle();
                return text;
            }
            await Task.Delay(10);
        }
        throw new InvalidOperationException($"No hay dialogo con la opcion '{option}'. Abierto: {(Overlay(page) is { } o ? DialogText(o) : "ninguno")}");
    }

    /// <summary>Espera a que la pagina tenga un dialogo abierto y devuelve sus textos.</summary>
    protected static async Task<string> WaitDialog(ContentPage page)
    {
        for (var i = 0; i < 200; i++)
        {
            if (Overlay(page) is { } overlay)
                return DialogText(overlay);
            await Task.Delay(10);
        }
        throw new InvalidOperationException("No se abrio ningun dialogo.");
    }

    protected static Grid? Overlay(ContentPage page) =>
        (page.Content as Grid)?.Children.OfType<Grid>().FirstOrDefault(g => g.StyleId == "__modernDialogOverlay");

    private static string DialogText(Grid overlay) =>
        string.Join(" | ", overlay.GetVisualTreeDescendants().OfType<Label>().Select(l => l.Text));

    /// <summary>Deja correr lo que el code-behind lanzo sin esperar (async void).</summary>
    protected static async Task Settle(int rounds = 5)
    {
        for (var i = 0; i < rounds; i++)
            await Task.Delay(10);
    }

    /// <summary>Espera a que se cumpla la condicion (lo lanzado sin esperar termina en otro hilo).</summary>
    protected static async Task Until(Func<bool> condition, string what)
    {
        for (var i = 0; i < 400; i++)
        {
            if (condition())
                return;
            await Task.Delay(10);
        }
        throw new TimeoutException("No llego a pasar: " + what);
    }

    public virtual void Dispose()
    {
        Filter.Dispose();
        Essentials.Uninstall();
        IPlatformApplication.Current = null;
        Application.Current = null;
        RouteService.PendingRouteToLoad = null;
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
        try { Directory.Delete(FileSystem.AppDataDirectory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

/// <summary>
/// Lo de MAUI Essentials que fuera del movil lanza «not implemented in the portable version»:
/// version de la app, plataforma, correo, navegador y selector de ficheros. Se ponen con los
/// SetCurrent/SetDefault internos de MAUI (los mismos que usa MAUI en sus pruebas).
/// </summary>
public sealed class EssentialsFakes
{
    public string Version { get; set; } = "2026.10.25.0";
    public List<string> Opened { get; } = [];
    public Exception? OpenThrows { get; set; }
    /// <summary>Lo que devuelve el selector de ficheros: ruta de un fichero de verdad, o null (cancelar).</summary>
    public string? PickedFile { get; set; }
    public string? PickerTitle { get; private set; }

    private static readonly (Type Type, string Setter)[] Targets =
    [
        (typeof(AppInfo), "SetCurrent"),
        (typeof(Microsoft.Maui.Devices.DeviceInfo), "SetCurrent"),
        (typeof(Launcher), "SetDefault"),
        (typeof(Browser), "SetDefault"),
        (typeof(FilePicker), "SetDefault"),
    ];

    public void Install()
    {
        Set(typeof(AppInfo), Fake<IAppInfo>((m, _) => m.Name switch
        {
            "get_VersionString" => Version,
            "get_Name" => "Hiker",
            "get_PackageName" => "com.socratic.hiker",
            "get_BuildString" => "1",
            "get_Version" => System.Version.Parse(Version),
            "get_RequestedTheme" => AppTheme.Light,
            _ => Default(m.ReturnType),
        }));
        Set(typeof(Microsoft.Maui.Devices.DeviceInfo), Fake<Microsoft.Maui.Devices.IDeviceInfo>((m, _) => m.Name switch
        {
            "get_Platform" => Microsoft.Maui.Devices.DevicePlatform.Android,
            "get_Idiom" => Microsoft.Maui.Devices.DeviceIdiom.Phone,
            "get_DeviceType" => Microsoft.Maui.Devices.DeviceType.Virtual,
            "get_Version" => new Version(16, 0),
            _ => Default(m.ReturnType),
        }));
        Set(typeof(Launcher), Fake<ILauncher>((m, a) => Open(m, a)));
        Set(typeof(Browser), Fake<IBrowser>((m, a) => Open(m, a)));
        Set(typeof(FilePicker), Fake<IFilePicker>((m, a) =>
        {
            if (m.Name != "PickAsync")
                return Default(m.ReturnType);
            PickerTitle = (a?[0] as PickOptions)?.PickerTitle;
            return Task.FromResult<FileResult?>(PickedFile is null ? null : new FileResult(PickedFile));
        }));
    }

    public void Uninstall()
    {
        foreach (var (type, _) in Targets)
            Set(type, null);
    }

    private object? Open(MethodInfo m, object?[]? a)
    {
        if (!m.Name.StartsWith("Open", StringComparison.Ordinal))
            return Default(m.ReturnType);
        Opened.Add(a?[0]?.ToString() ?? "");
        if (OpenThrows is not null)
            return m.ReturnType == typeof(Task<bool>) ? Task.FromException<bool>(OpenThrows) : Task.FromException(OpenThrows);
        return m.ReturnType == typeof(Task<bool>) ? Task.FromResult(true) : Task.CompletedTask;
    }

    private static void Set(Type type, object? value)
    {
        var setter = Targets.First(t => t.Type == type).Setter;
        var method = type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .First(x => x.Name == setter && x.GetParameters().Length == 1);
        method.Invoke(null, [value]);
    }

    private static T Fake<T>(Func<MethodInfo, object?[]?, object?> answer) where T : class
    {
        var proxy = DispatchProxy.Create<T, AnswerProxy>();
        ((AnswerProxy)(object)proxy).Answer = answer;
        return proxy;
    }

    private static object? Default(Type type) =>
        type == typeof(void) ? null
        : type == typeof(Task) ? Task.CompletedTask
        : type.IsValueType ? Activator.CreateInstance(type) : null;

    public class AnswerProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Answer { get; set; } = (_, _) => null;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Answer(targetMethod!, args);
    }
}

/// <summary>La app «en marcha»: de aqui sacan las paginas los servicios cuando no tienen Handler.</summary>
public sealed class TestPlatformApplication(IServiceProvider services, IApplication application) : IPlatformApplication
{
    public IServiceProvider Services { get; } = services;
    public IApplication Application { get; } = application;
}

/// <summary>Dispatcher de prueba: ejecuta en el acto; los temporizadores solo avanzan con <see cref="TickAll"/>.</summary>
public sealed class TestDispatcher : IDispatcher
{
    public List<TestTimer> Timers { get; } = [];

    public bool IsDispatchRequired => false;

    public bool Dispatch(Action action)
    {
        action();
        return true;
    }

    public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);

    public IDispatcherTimer CreateTimer()
    {
        var timer = new TestTimer();
        Timers.Add(timer);
        return timer;
    }

    /// <summary>Un golpe de reloj en todos los temporizadores en marcha.</summary>
    public void TickAll()
    {
        foreach (var t in Timers.Where(t => t.IsRunning).ToList())
            t.Fire();
    }
}

public sealed class TestTimer : IDispatcherTimer
{
    public TimeSpan Interval { get; set; }
    public bool IsRepeating { get; set; } = true;
    public bool IsRunning { get; private set; }
    public event EventHandler? Tick;
    public void Start() => IsRunning = true;
    public void Stop() => IsRunning = false;
    public void Fire() => Tick?.Invoke(this, EventArgs.Empty);
}

/// <summary>Manejador de la App sin plataforma: solo aporta el MauiContext con el gestor de animaciones.</summary>
public sealed class TestAppHandler() : Microsoft.Maui.Handlers.ElementHandler<IApplication, object>(new PropertyMapper<IApplication, TestAppHandler>())
{
    protected override object CreatePlatformElement() => new();
}

/// <summary>Manejador de la ventana sin plataforma: el Shell saca de aqui el contenedor para crear sus paginas.</summary>
public sealed class TestWindowHandler() : Microsoft.Maui.Handlers.ElementHandler<IWindow, object>(new PropertyMapper<IWindow, TestWindowHandler>())
{
    protected override object CreatePlatformElement() => new();
}

/// <summary>
/// WebView sin navegador: contesta el JavaScript que le manda el mapa (que ya esta listo) y apunta
/// los scripts, para comprobar que la pantalla le habla al mapa.
/// </summary>
public sealed class TestWebViewHandler : Microsoft.Maui.Handlers.ViewHandler<IWebView, object>
{
    public List<string> Scripts { get; } = [];

    public TestWebViewHandler() : base(new PropertyMapper<IWebView, TestWebViewHandler>(),
        new CommandMapper<IWebView, TestWebViewHandler>
        {
            [nameof(IWebView.EvaluateJavaScriptAsync)] = (h, _, arg) =>
            {
                if (arg is Microsoft.Maui.EvaluateJavaScriptAsyncRequest r)
                {
                    h.Scripts.Add(r.Script);
                    r.SetResult(r.Script.Contains("centerOnLocation === 'function'") ? "\"yes\"" : "null");
                }
            },
        })
    {
    }

    protected override object CreatePlatformView() => new();
}

/// <summary>HTTP sin red: contesta el JSON dado o falla como si no hubiera conexion.</summary>
public sealed class StubHandler(Func<string?> json) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        json() is { } body
            ? Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") })
            : Task.FromException<HttpResponseMessage>(new HttpRequestException("sin red"));
}

public sealed class TestDispatcherProvider(IDispatcher dispatcher) : IDispatcherProvider
{
    public IDispatcher? GetForCurrentThread() => dispatcher;
}

