using System.Diagnostics;
using System.Runtime;
using System.Text;
using Corrector.Motor;
using static Corrector.App.Texto;
using Microsoft.Win32;

namespace Corrector.App;

/// <summary>Registro en disco, siempre fuera del hilo de captura. Los errores no contienen texto del usuario.</summary>
static class Registro
{
    public static string Carpeta = "";
    static readonly System.Collections.Concurrent.BlockingCollection<(string f, string l)> Cola = [];
    static Registro() => new Thread(() => { foreach (var (f, l) in Cola.GetConsumingEnumerable()) try { File.AppendAllText(Path.Combine(Carpeta, f), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{l}\n"); } catch (IOException) { } }) { IsBackground = true }.Start();
    public static void Error(Exception e) => Cola.Add(("errores.log", $"{e.GetType().Name}: {e.StackTrace?.Replace("\n", " | ")}"));
    public static void Palabra(string l) => Cola.Add(("diagnostico.log", l));
}

/// <summary>Interfaz en español si Windows está en español; en inglés en cualquier otro caso.</summary>
static class Texto
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();
    public static bool Ingles = (GetUserDefaultUILanguage() & 0x3FF) != 0x0A;
    public static string T(string es, string en) => Ingles ? en : es;
}

static class Program
{
    const string Clave = @"Software\Microsoft\Windows\CurrentVersion\Run"; public const string Nombre = "HelpMeType";

    /// <summary>Opciones: --instalar | --desinstalar (con --silencioso no pregunta; con --sin-inicio no arranca con Windows), --portable, --datos &lt;carpeta&gt; (configuración y aprendizaje), --informe &lt;archivo&gt; (vuelca contadores cada segundo; lo usan las pruebas).</summary>
    [STAThread]
    static void Main(string[] a)
    {
        if (a.Contains("--en")) Ingles = true; if (a.Contains("--es")) Ingles = false;
        string? Op(string n) { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        string datos = Op("--datos") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Nombre, "datos");
        ApplicationConfiguration.Initialize(); bool callado = a.Contains("--silencioso");
        if (a.Contains("--desinstalar")) { Instalador.Desinstalar(callado); return; }
        if (a.Contains("--instalar") || (Op("--datos") is null && !a.Contains("--portable") && !Instalador.EstoyInstalado)) { if (!Instalador.Ofrecer(callado, a.Contains("--sin-inicio"))) return; }
        using var unico = new Mutex(true, "HelpMeType-" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(datos.ToLowerInvariant())))[..12], out bool primero); if (!primero) return;
        Directory.CreateDirectory(datos); Registro.Carpeta = datos; GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        string modelo = Instalador.PrepararModelo(Instalador.EstoyInstalado ? Instalador.Carpeta : datos);
        var cfg = Configuracion.Cargar(Path.Combine(datos, "config.json")); var personal = new Personal(Path.Combine(datos, "personal.json"));
        using var m = new Modelo(modelo); using var g = new Ganchos(cfg, new MotorCorreccion(m, personal) { IdiomaInicial = Ingles ? -.7 : .7 }, personal);
        using var b = new Bandeja(cfg, personal, g, datos);
        if (Op("--informe") is { } inf) { var t = new System.Windows.Forms.Timer { Interval = 500, Enabled = true }; t.Tick += (_, _) => { try { File.WriteAllText(inf, b.Informe()); } catch (IOException) { } }; }
        Application.Run();
    }

    public static bool InicioConWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Clave); return k?.GetValue(Nombre) != null; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Clave); if (value) k.SetValue(Nombre, $"\"{Instalador.Exe}\""); else k.DeleteValue(Nombre, false); }
    }
}

sealed class Bandeja : IDisposable
{
    readonly NotifyIcon _i = new() { Visible = true }; readonly Configuracion _c; readonly Personal _p; readonly Ganchos _g; readonly string _d;

    public Bandeja(Configuracion c, Personal p, Ganchos g, string datos)
    {
        _c = c; _p = p; _g = g; _d = datos; var m = new ContextMenuStrip();
        ToolStripMenuItem It(ToolStripItemCollection en, string t, Func<bool>? marcado, Action f) { var x = new ToolStripMenuItem(t, null, (_, _) => { f(); }) { Tag = marcado }; en.Add(x); return x; }
        It(m.Items, T("Corrector activo", "Active"), () => _c.Activo, Alternar);
        m.Items.Add(new ToolStripSeparator());
        foreach (var (k, t) in new[] { ("auto", T("Español e inglés", "Spanish and English")), ("es", T("Solo español", "Spanish only")), ("en", T("Solo inglés", "English only")) }) It(m.Items, t, () => _c.Idioma == k, () => { _c.Idioma = k; Guardar(); });
        m.Items.Add(new ToolStripSeparator());
        var n = new ToolStripMenuItem(T("Agresividad", "Strictness")); m.Items.Add(n);
        foreach (var v in Enum.GetValues<Nivel>()) It(n.DropDownItems, NombreNivel(v), () => _c.Nivel == v, () => { _c.Nivel = v; Guardar(); });
        It(m.Items, T("Corregir también al pulsar Intro", "Also correct on Enter"), () => _c.CorregirAlPulsarIntro, () => { _c.CorregirAlPulsarIntro ^= true; Guardar(); });
        It(m.Items, T("Aprender de mis correcciones", "Learn from my fixes"), () => _c.AprenderCorreccionesManuales, () => { _c.AprenderCorreccionesManuales ^= true; Guardar(); });
        It(m.Items, T("Iniciar con Windows", "Start with Windows"), () => Program.InicioConWindows, () => Program.InicioConWindows ^= true);
        m.Items.Add(new ToolStripSeparator());
        It(m.Items, T("Estado y diagnóstico…", "Status and diagnostics…"), null, () => MessageBox.Show(Informe(), T("HelpMeType: estado", "HelpMeType: status")));
        It(m.Items, T("Registrar palabras para diagnóstico (guarda texto)", "Log words for diagnostics (stores text)"), () => _c.DiagnosticoConPalabras, () =>
        {
            if (!_c.DiagnosticoConPalabras && MessageBox.Show(T("Se guardarán en diagnostico.log las palabras sueltas que escribas en las aplicaciones autorizadas, hasta que lo desactives. ¿Continuar?", "Single words you type in the enabled apps will be saved to diagnostico.log until you turn this off. Continue?"), "HelpMeType", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            _c.DiagnosticoConPalabras ^= true; Guardar();
        });
        It(m.Items, T("Editar diccionario personal", "Edit personal dictionary"), null, () => { string f = Path.Combine(_d, "personal.json"); if (!File.Exists(f)) File.WriteAllText(f, "{\n  \"Protegidas\": [],\n  \"Reglas\": {}\n}\n"); Abrir(f); });
        It(m.Items, T("Editar configuración", "Edit settings"), null, () => Abrir(_c.Ruta));
        It(m.Items, T("Recargar archivos editados", "Reload edited files"), null, Recargar);
        m.Items.Add(new ToolStripSeparator()); It(m.Items, T("Salir", "Exit"), null, Application.Exit);
        m.Opening += (_, _) => Marcar(m.Items); _i.ContextMenuStrip = m; _i.DoubleClick += (_, _) => Alternar(); Pintar();
    }

    static void Marcar(ToolStripItemCollection c) { foreach (var x in c.OfType<ToolStripMenuItem>()) { if (x.Tag is Func<bool> f) x.Checked = f(); Marcar(x.DropDownItems); } }
    void Alternar() { _c.Activo ^= true; Guardar(); }
    void Guardar() { _c.Guardar(); _g.AplicarConfiguracion(); Pintar(); }
    static void Abrir(string f) => Process.Start(new ProcessStartInfo("notepad.exe", $"\"{f}\"") { UseShellExecute = true });
    void Recargar()
    {
        var n = Configuracion.Cargar(_c.Ruta); foreach (var p in typeof(Configuracion).GetProperties()) p.SetValue(_c, p.GetValue(n));
        _g.EnHilo(_p.Recargar); _g.AplicarConfiguracion(); Pintar();
    }

    static string NombreNivel(Nivel v) => v switch { Nivel.Prudente => T("Prudente", "Cautious"), Nivel.Agresivo => T("Agresivo", "Aggressive"), _ => "Normal" };

    public string Informe() => Ingles ? InformeEn() : InformeEs();

    string InformeEs()
    {
        var e = _g.Est; long S(Suceso s) => e.Sucesos[(int)s]; var t = e.Resumen(); var p = Process.GetCurrentProcess();
        return $"""
            Estado: {(_c.Activo ? "activo" : "en pausa")} · {_c.Nivel} · idioma {_c.Idioma}
            Ventana actual: {_g.Aplicacion} ({(_g.Instalado ? $"vigilada, campo {_g.EstadoCampo}" : "excluida: sin ganchos")})

            Pulsaciones vistas: {e.Teclas}
            Palabras terminadas: {S(Suceso.Palabra)}
              corregidas: {S(Suceso.Corregida)}
              anterior revisada con la palabra siguiente: {S(Suceso.TildeRevisada)}
              sin cambios: {S(Suceso.SinCambio)}
              dudosas (no se tocan): {S(Suceso.Dudosa)}
              protegidas: {S(Suceso.Protegida) + S(Suceso.NoAnalizable)}
            Descartadas por posición del cursor desconocida: {S(Suceso.BordeDesconocido)}
            Deshechas por ti: {S(Suceso.Deshecha)} · aprendidas: {S(Suceso.Aprendida)}

            Latencia por palabra (ms): p50 {t.p50:F2} · p95 {t.p95:F2} · p99 {t.p99:F2} · máx {t.max:F2} (n={t.n})
            Inyecciones fallidas: {e.InyeccionesFallidas} · ganchos reinstalados: {e.GanchosReinstalados}
            Consultas de campo: {e.Sondas} (sin posición: {e.SondasSinRespuesta}; contraseñas: {e.Contrasenas})
            Memoria: {p.PrivateMemorySize64 >> 20} MB privados, {p.WorkingSet64 >> 20} MB residentes · {p.Threads.Count} hilos
            CPU: {p.TotalProcessorTime.TotalSeconds:F1} s en {(DateTime.Now - p.StartTime).TotalMinutes:F0} min ({100 * p.TotalProcessorTime.TotalSeconds / Math.Max(1, (DateTime.Now - p.StartTime).TotalSeconds) / Environment.ProcessorCount:F3} % del equipo)
            """;
    }

    string InformeEn()
    {
        var e = _g.Est; long S(Suceso s) => e.Sucesos[(int)s]; var t = e.Resumen(); var p = Process.GetCurrentProcess();
        return $"""
            Status: {(_c.Activo ? "active" : "paused")} · {NombreNivel(_c.Nivel)} · language {_c.Idioma}
            Current window: {_g.Aplicacion} ({(_g.Instalado ? $"watched, field {_g.EstadoCampo switch { Campo.Seguro => "ok", Campo.Contrasena => "password", Campo.FueraDePagina => "outside page", Campo.Pendiente => "checking", _ => "unknown" }}" : "excluded: not listening")})

            Keystrokes seen: {e.Teclas}
            Words finished: {S(Suceso.Palabra)}
              corrected: {S(Suceso.Corregida)}
              previous word fixed by the next one: {S(Suceso.TildeRevisada)}
              unchanged: {S(Suceso.SinCambio)}
              doubtful (left alone): {S(Suceso.Dudosa)}
              protected: {S(Suceso.Protegida) + S(Suceso.NoAnalizable)}
            Skipped, cursor position unknown: {S(Suceso.BordeDesconocido)}
            Undone by you: {S(Suceso.Deshecha)} · learned: {S(Suceso.Aprendida)}

            Time per word (ms): p50 {t.p50:F2} · p95 {t.p95:F2} · p99 {t.p99:F2} · max {t.max:F2} (n={t.n})
            Failed injections: {e.InyeccionesFallidas} · hooks reinstalled: {e.GanchosReinstalados}
            Field checks: {e.Sondas} (no position: {e.SondasSinRespuesta}; passwords: {e.Contrasenas})
            Memory: {p.PrivateMemorySize64 >> 20} MB private, {p.WorkingSet64 >> 20} MB resident · {p.Threads.Count} threads
            CPU: {p.TotalProcessorTime.TotalSeconds:F1} s in {(DateTime.Now - p.StartTime).TotalMinutes:F0} min ({100 * p.TotalProcessorTime.TotalSeconds / Math.Max(1, (DateTime.Now - p.StartTime).TotalSeconds) / Environment.ProcessorCount:F3} % of the machine)
            """;
    }

    void Pintar()
    {
        using var b = new Bitmap(32, 32); using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var f = new SolidBrush(_c.Activo ? Color.FromArgb(24, 128, 72) : Color.FromArgb(110, 110, 110)); g.FillEllipse(f, 0, 0, 31, 31);
            using var t = new Font("Segoe UI", 17, FontStyle.Bold, GraphicsUnit.Pixel); using var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }; g.DrawString("ñ", t, Brushes.White, new RectangleF(0, -1, 32, 32), c);
        }
        _i.Icon = Icon.FromHandle(b.GetHicon()); _i.Text = _c.Activo ? T("HelpMeType: activo", "HelpMeType: active") : T("HelpMeType: en pausa", "HelpMeType: paused");
    }
    public void Dispose() { _i.Visible = false; _i.Dispose(); }
}
