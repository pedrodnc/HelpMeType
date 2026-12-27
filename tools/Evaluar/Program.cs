// Evalúa el motor.  Uso: Evaluar <modelo.bin> [--nivel Normal] [--fallos conjunto] [--set P=valor ...] <jsonl...>
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Corrector.Motor;
Console.OutputEncoding = System.Text.Encoding.UTF8;
var par = new Parametros(); var nivel = Nivel.Normal; double inicial = .7; string? fallos = null; var archivos = new List<string>(); int maxFallos = 60;
for (int i = 1; i < args.Length; i++)
    if (args[i] == "--nivel") nivel = Enum.Parse<Nivel>(args[++i]);
    else if (args[i] == "--ingles") inicial = -.7;
    else if (args[i] == "--filas") Teclado.Establecer(args[++i].Split(','));
    else if (args[i] == "--fallos") fallos = args[++i];
    else if (args[i] == "--set") { var kv = args[++i].Split('='); var f = typeof(Parametros).GetField(kv[0])!; f.SetValue(par, Convert.ChangeType(double.Parse(kv[1], CultureInfo.InvariantCulture), f.FieldType)); }
    else archivos.Add(args[i]);
if (args.Contains("--ajustar")) { archivos.Remove("--ajustar"); Ajuste.Ejecutar(args[0], archivos, par); return; }
var sw = Stopwatch.StartNew(); using var modelo = new Modelo(args[0]); var motor = new MotorCorreccion(modelo, new Personal(), par) { Nivel = nivel, IdiomaInicial = inicial }; double carga = sw.Elapsed.TotalSeconds;
for (int i = 0; i < 300; i++) motor.Corregir("tecxlaado", ["mi"]);
var res = new SortedDictionary<string, int[]>(); var ms = new List<double>();
foreach (var l in archivos.SelectMany(File.ReadLines))
{
    using var j = JsonDocument.Parse(l); string c = j.RootElement.GetProperty("conjunto").GetString()!;
    var a = j.RootElement.GetProperty("entrada").EnumerateArray().Select(x => x.GetString()!).ToArray(); var b = j.RootElement.GetProperty("esperado").EnumerateArray().Select(x => x.GetString()!).ToArray();
    if (!res.TryGetValue(c, out var r)) res[c] = r = new int[6];
    var ctx = new List<string>(); var sal = new string[a.Length];
    for (int i = 0; i < a.Length; i++)
    {
        long t = Stopwatch.GetTimestamp(); var o = motor.Corregir(a[i], ctx); sal[i] = o.Texto; ctx.Add(o.Texto);
        // Con la palabra nueva como contexto derecho se revisa la tilde de la anterior.
        if (i > 0 && (motor.RevisarAnterior(a[i - 1], sal[i - 1], ctx.Take(i - 1).ToList(), o.Texto) ?? motor.Reconsiderar(a[i - 1], sal[i - 1], ctx.Take(i - 1).ToList(), o.Texto)) is { } rev) { sal[i - 1] = rev; ctx[i - 1] = rev; }
        ms.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
    }
    for (int i = 0; i < a.Length; i++)
    {
        if (a[i] == b[i]) { r[0]++; if (sal[i] != b[i]) r[1]++; }
        else { r[2]++; if (sal[i] == b[i]) r[3]++; else if (sal[i] == a[i]) r[4]++; else r[5]++; }
        if (c == fallos && sal[i] != b[i] && maxFallos-- > 0) Console.WriteLine($"  {a[i]} -> {sal[i]} (esperado {b[i]})   | {string.Join(' ', a)}");
    }
}
ms.Sort(); double Q(double p) => ms[Math.Min(ms.Count - 1, (int)(ms.Count * p))];
Console.WriteLine($"## v3 {nivel} carga={carga:F2}s RAM={Process.GetCurrentProcess().WorkingSet64 >> 20}MB p50={Q(.5):F3} p95={Q(.95):F3} p99={Q(.99):F3} max={ms[^1]:F2} ms");
foreach (var (k, r) in res)
    Console.WriteLine($"{k,-15} erratas={r[2],5} corregidas={100.0 * r[3] / Math.Max(1, r[2]),5:F1}% sin_tocar={100.0 * r[4] / Math.Max(1, r[2]),5:F1}% mal_corregidas={100.0 * r[5] / Math.Max(1, r[2]),5:F1}% | correctas={r[0],5} dañadas={100.0 * r[1] / Math.Max(1, r[0]):F2}%");
