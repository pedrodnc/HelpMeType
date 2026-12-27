using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Corrector.Motor;

namespace Corrector.App;

public sealed class Configuracion
{
    public bool Activo { get; set; } = true;
    public Nivel Nivel { get; set; } = Nivel.Normal;
    /// <summary>auto | es | en</summary>
    public string Idioma { get; set; } = "auto";
    public bool CorregirAlPulsarIntro { get; set; } = true;
    public bool AprenderCorreccionesManuales { get; set; } = true;
    /// <summary>Si es true, escribe palabras sueltas en diagnostico.log. Desactivado por defecto.</summary>
    public bool DiagnosticoConPalabras { get; set; }
    public List<string> Aplicaciones { get; set; } = ["ChatGPT.exe", "Claude.exe", "WhatsApp.exe", "WhatsApp.Root.exe", "Discord.exe", "Obsidian.exe"];
    /// <summary>Navegadores: solo se corrige dentro de la página (no en la barra de direcciones) y si Windows confirma que el campo no es de contraseña.</summary>
    public List<string> AplicacionesEstrictas { get; set; } = ["brave.exe", "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "vivaldi.exe"];

    static readonly JsonSerializerOptions O = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() } };
    [JsonIgnore] public string Ruta = "";

    public static Configuracion Cargar(string ruta)
    {
        Configuracion? c = null;
        if (File.Exists(ruta)) try { c = JsonSerializer.Deserialize<Configuracion>(File.ReadAllText(ruta), O); } catch (JsonException) { File.Copy(ruta, ruta + ".corrupto", true); }
        bool nueva = c is null; c ??= new(); c.Ruta = ruta; if (nueva) c.Guardar(); return c;
    }
    public void Guardar() { Directory.CreateDirectory(Path.GetDirectoryName(Ruta)!); File.WriteAllText(Ruta, JsonSerializer.Serialize(this, O)); }
}

/// <summary>Contadores sin contenido: nunca guardan texto.</summary>
public sealed class Estadisticas
{
    public readonly long[] Sucesos = new long[Enum.GetValues<Suceso>().Length];
    public long Teclas, InyeccionesFallidas, GanchosReinstalados, Sondas, SondasSinRespuesta, Contrasenas;
    readonly double[] _ms = new double[4096]; int _n;
    public void Latencia(double ms) { _ms[_n % _ms.Length] = ms; _n++; }
    public (double p50, double p95, double p99, double max, int n) Resumen()
    {
        int n = Math.Min(_n, _ms.Length); if (n == 0) return default; var a = _ms[..n]; Array.Sort(a);
        return (a[n / 2], a[(int)(n * .95)], a[(int)(n * .99)], a[^1], _n);
    }
}
