using System.Diagnostics;
using System.Runtime;
using System.Text;
using Corrector.Motor;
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

static class Program
{
    const string Clave = @"Software\Microsoft\Windows\CurrentVersion\Run"; public const string Nombre = "CorrectorTeclado";

    /// <summary>Opciones: --instalar | --desinstalar (con --silencioso no pregunta), --portable, --datos &lt;carpeta&gt; (configuración y aprendizaje), --informe &lt;archivo&gt; (vuelca contadores cada segundo; lo usan las pruebas).</summary>
    [STAThread]
    static void Main(string[] a)
    {
        string? Op(string n) { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        string datos = Op("--datos") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Nombre, "datos");
        ApplicationConfiguration.Initialize(); bool callado = a.Contains("--silencioso");
        if (a.Contains("--desinstalar")) { Instalador.Desinstalar(callado); return; }
        if (a.Contains("--instalar") || (Op("--datos") is null && !a.Contains("--portable") && !Instalador.EstoyInstalado)) { if (!Instalador.Ofrecer(callado)) return; }
        using var unico = new Mutex(true, "CorrectorTeclado-" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(datos.ToLowerInvariant())))[..12], out bool primero); if (!primero) return;
        Directory.CreateDirectory(datos); Registro.Carpeta = datos; GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        string modelo = Instalador.PrepararModelo(Instalador.EstoyInstalado ? Instalador.Carpeta : datos);
        var cfg = Configuracion.Cargar(Path.Combine(datos, "config.json")); var personal = new Personal(Path.Combine(datos, "personal.json"));
        using var m = new Modelo(modelo); using var g = new Ganchos(cfg, new MotorCorreccion(m, personal), personal);
        using var b = new Bandeja(cfg, personal, g, datos);
        if (Op("--informe") is { } inf) { var t = new System.Windows.Forms.Timer { Interval = 500, Enabled = true }; t.Tick += (_, _) => { try { File.WriteAllText(inf, b.Informe()); } catch (IOException) { } }; }
        Application.Run();
    }

    public static bool InicioConWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Clave); return k?.GetValue(Nombre) != null; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Clave); if (value) k.SetValue(Nombre, $"\"{Environment.ProcessPath}\""); else k.DeleteValue(Nombre, false); }
    }
}

sealed class Bandeja : IDisposable
{
    readonly NotifyIcon _i = new() { Visible = true }; readonly Configuracion _c; readonly Personal _p; readonly Ganchos _g; readonly string _d;

    public Bandeja(Configuracion c, Personal p, Ganchos g, string datos)
    {
        _c = c; _p = p; _g = g; _d = datos; var m = new ContextMenuStrip();
        ToolStripMenuItem It(ToolStripItemCollection en, string t, Func<bool>? marcado, Action f) { var x = new ToolStripMenuItem(t, null, (_, _) => { f(); }) { Tag = marcado }; en.Add(x); return x; }
        It(m.Items, "Corrector activo", () => _c.Activo, Alternar);
        var n = new ToolStripMenuItem("Agresividad"); m.Items.Add(n);
        foreach (var v in Enum.GetValues<Nivel>()) It(n.DropDownItems, v.ToString(), () => _c.Nivel == v, () => { _c.Nivel = v; Guardar(); });
        var l = new ToolStripMenuItem("Idioma"); m.Items.Add(l);
        foreach (var (k, t) in new[] { ("auto", "Automático"), ("es", "Español"), ("en", "Inglés") }) It(l.DropDownItems, t, () => _c.Idioma == k, () => { _c.Idioma = k; Guardar(); });
        m.Items.Add(new ToolStripSeparator());
        It(m.Items, "Corregir también al pulsar Intro", () => _c.CorregirAlPulsarIntro, () => { _c.CorregirAlPulsarIntro ^= true; Guardar(); });
        It(m.Items, "Aprender de mis correcciones", () => _c.AprenderCorreccionesManuales, () => { _c.AprenderCorreccionesManuales ^= true; Guardar(); });
        It(m.Items, "Iniciar con Windows", () => Program.InicioConWindows, () => Program.InicioConWindows ^= true);
        m.Items.Add(new ToolStripSeparator());
        It(m.Items, "Estado y diagnóstico…", null, () => MessageBox.Show(Informe(), "Corrector: estado"));
        It(m.Items, "Registrar palabras para diagnóstico (guarda texto)", () => _c.DiagnosticoConPalabras, () =>
        {
            if (!_c.DiagnosticoConPalabras && MessageBox.Show("Se guardarán en diagnostico.log las palabras sueltas que escribas en las aplicaciones autorizadas, hasta que lo desactives. ¿Continuar?", "Corrector", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            _c.DiagnosticoConPalabras ^= true; Guardar();
        });
        It(m.Items, "Editar diccionario personal", null, () => { string f = Path.Combine(_d, "personal.json"); if (!File.Exists(f)) File.WriteAllText(f, "{\n  \"Protegidas\": [],\n  \"Reglas\": {}\n}\n"); Abrir(f); });
        It(m.Items, "Editar configuración", null, () => Abrir(_c.Ruta));
        It(m.Items, "Recargar archivos editados", null, Recargar);
        m.Items.Add(new ToolStripSeparator()); It(m.Items, "Salir", null, Application.Exit);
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

    public string Informe()
    {
        var e = _g.Est; long S(Suceso s) => e.Sucesos[(int)s]; var t = e.Resumen(); var p = Process.GetCurrentProcess();
        return $"""
            Estado: {(_c.Activo ? "activo" : "en pausa")} · {_c.Nivel} · idioma {_c.Idioma}
            Ventana actual: {_g.Aplicacion} ({(_g.Instalado ? $"vigilada, campo {_g.EstadoCampo}" : "excluida: sin ganchos")})

            Pulsaciones vistas: {e.Teclas}
            Palabras terminadas: {S(Suceso.Palabra)}
              corregidas: {S(Suceso.Corregida)}
              tildes revisadas con la palabra siguiente: {S(Suceso.TildeRevisada)}
              sin cambios: {S(Suceso.SinCambio)}
              dudosas (no se tocan): {S(Suceso.Dudosa)}
              protegidas: {S(Suceso.Protegida) + S(Suceso.NoAnalizable)}
            Descartadas por posición del cursor desconocida: {S(Suceso.BordeDesconocido)}
            Deshechas por ti: {S(Suceso.Deshecha)} · aprendidas: {S(Suceso.Aprendida)}

            Latencia por palabra (ms): p50 {t.p50:F2} · p95 {t.p95:F2} · p99 {t.p99:F2} · máx {t.max:F2} (n={t.n})
            Inyecciones fallidas: {e.InyeccionesFallidas} · ganchos reinstalados: {e.GanchosReinstalados}
            Consultas de campo: {e.Sondas} (sin posición: {e.SondasSinRespuesta}; contraseñas: {e.Contrasenas})
            Memoria: {p.PrivateMemorySize64 >> 20} MB privados, {p.WorkingSet64 >> 20} MB residentes · CPU total: {p.TotalProcessorTime.TotalSeconds:F1} s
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
        _i.Icon = Icon.FromHandle(b.GetHicon()); _i.Text = _c.Activo ? "Corrector: activo" : "Corrector: en pausa";
    }
    public void Dispose() { _i.Visible = false; _i.Dispose(); }
}
