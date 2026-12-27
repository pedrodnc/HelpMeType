using System.Text.Encodings.Web;
using System.Text.Json;

namespace Corrector.Motor;

/// <summary>
/// Diccionario personal y aprendizaje. Guarda únicamente palabras sueltas (nunca frases):
/// protegidas, reglas escritas por el usuario, correcciones rechazadas y parejas aprendidas.
/// </summary>
public sealed class Personal
{
    public sealed class Datos
    {
        public SortedSet<string> Protegidas { get; set; } = [];
        public SortedDictionary<string, string> Reglas { get; set; } = [];
        public SortedDictionary<string, int> Rechazadas { get; set; } = [];
        public SortedDictionary<string, int> Aprendidas { get; set; } = [];
    }
    /// <summary>Veces que hay que repetir la misma corrección manual para que se convierta en regla.</summary>
    public const int Repeticiones = 2;
    /// <summary>Una palabra desconocida pasa a protegida al primer rechazo. En una válida («esta»→«está») hacen falta tres, porque depende del contexto.</summary>
    const int TopeRechazo = 3;
    static readonly JsonSerializerOptions Opciones = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    readonly string? _ruta; Datos _d = new(); readonly Dictionary<string, string> _activas = [];
    public Personal(string? ruta = null) { _ruta = ruta; Recargar(); }
    public IReadOnlySet<string> Protegidas => _d.Protegidas;

    public void Recargar()
    {
        if (_ruta != null && File.Exists(_ruta))
            try { _d = JsonSerializer.Deserialize<Datos>(File.ReadAllText(_ruta)) ?? new(); }
            catch (JsonException) { File.Copy(_ruta, _ruta + ".corrupto", true); _d = new(); }
        _activas.Clear();
        foreach (var (k, n) in _d.Aprendidas) if (n >= Repeticiones && k.Split('>') is [var a, var b]) _activas[a] = b;
        foreach (var (a, b) in _d.Reglas) _activas[a.ToLowerInvariant()] = b;
    }

    public string? Regla(string w) => _activas.GetValueOrDefault(w);
    public bool Rechazada(string w, string c) => _d.Rechazadas.Count > 0 && _d.Rechazadas.GetValueOrDefault(w + ">" + c.ToLowerInvariant()) >= TopeRechazo;

    /// <summary>El usuario deshizo la corrección.</summary>
    public void Rechazar(string original, string corregida, bool originalValida = false)
    {
        string a = original.ToLowerInvariant(), b = corregida.ToLowerInvariant();
        if (originalValida) _d.Rechazadas[a + ">" + b] = _d.Rechazadas.GetValueOrDefault(a + ">" + b) + 1; else _d.Protegidas.Add(a); _d.Aprendidas.Remove(a + ">" + b); if (Regla(a)?.ToLowerInvariant() == b) _d.Reglas.Remove(a);
        Guardar();
    }

    /// <summary>El usuario borró una palabra y la reescribió. Solo aprende de palabras desconocidas.</summary>
    public bool Aprender(string antes, string despues)
    {
        string a = antes.ToLowerInvariant(), b = despues.ToLowerInvariant(), k = a + ">" + b;
        if (_d.Protegidas.Contains(a) || _d.Rechazadas.ContainsKey(k)) return false;
        _d.Aprendidas[k] = _d.Aprendidas.GetValueOrDefault(k) + 1; Guardar();
        return _d.Aprendidas[k] >= Repeticiones;
    }

    public void Proteger(string w) { _d.Protegidas.Add(w.ToLowerInvariant()); Guardar(); }

    void Guardar()
    {
        if (_ruta != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_ruta)!);
            File.WriteAllText(_ruta + ".tmp", JsonSerializer.Serialize(_d, Opciones)); File.Move(_ruta + ".tmp", _ruta, true);
        }
        _activas.Clear();
        foreach (var (k, n) in _d.Aprendidas) if (n >= Repeticiones && k.Split('>') is [var a, var b]) _activas[a] = b;
        foreach (var (a, b) in _d.Reglas) _activas[a.ToLowerInvariant()] = b;
    }
}
