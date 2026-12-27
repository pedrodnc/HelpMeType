using System.Collections.Concurrent;
using System.Text.Json;
using Corrector.Motor;

/// <summary>Descenso por coordenadas sobre el conjunto dev. Penaliza mucho más dañar que no corregir.</summary>
static class Ajuste
{
    public static void Ejecutar(string ruta, List<string> archivos, Parametros p)
    {
        using var modelo = new Modelo(ruta);
        var datos = archivos.SelectMany(File.ReadLines).Select(l => { using var j = JsonDocument.Parse(l); var e = j.RootElement; string[] A(string k) => e.GetProperty(k).EnumerateArray().Select(x => x.GetString()!).ToArray(); return (c: e.GetProperty("conjunto").GetString()!, a: A("entrada"), b: A("esperado")); }).Where((x, i) => x.c.StartsWith("real") || x.c.StartsWith("tec") || i % 3 == 0).ToArray();
        double Nota(Parametros q)
        {
            var m = new MotorCorreccion(modelo, new Personal(), q); double n = 0;
            foreach (var (c, a, b) in datos)
            {
                double peso = c.StartsWith("real") ? 4 : c == "es_sin_tildes" ? .5 : 1; var ctx = new List<string>();
                for (int i = 0; i < a.Length; i++)
                {
                    string o = m.Corregir(a[i], ctx).Texto;
                    n += peso * (a[i] == b[i] ? (o == b[i] ? 0 : -6) : o == b[i] ? 1 : o == a[i] ? 0 : -1.5); ctx.Add(o);
                }
            }
            return n;
        }
        double mejor = Nota(p); Console.WriteLine($"inicio {mejor:F0}");
        var campos = typeof(Parametros).GetFields().Where(f => f.Name is "Umbral" or "UmbralTilde" or "UmbralRival" or "ExtraCorta" or "Desconocida" or "DescuentoFrecuencia" or "UmbralRara" or "UmbralReal").ToArray();
        for (int ronda = 0; ronda < 3; ronda++)
        {
            double antes = mejor; double paso = ronda == 0 ? .5 : ronda == 1 ? .25 : .12;
            foreach (var f in campos)
            {
                var r = new ConcurrentBag<(double n, object v)>(); double v0 = Convert.ToDouble(f.GetValue(p));
                Parallel.ForEach(new[] { -2 * paso, -paso, paso, 2 * paso }, new ParallelOptions { MaxDegreeOfParallelism = 4 }, d =>
                { var q = new Parametros(); foreach (var g in typeof(Parametros).GetFields()) g.SetValue(q, g.GetValue(p)); object v = Convert.ChangeType(v0 + d * (f.Name == "PesoContexto" ? .3 : 1), f.FieldType); if (Convert.ToDouble(v) < .05 && v0 > 0) return; f.SetValue(q, v); r.Add((Nota(q), v)); });
                if (r.IsEmpty) continue; var (n, w) = r.MaxBy(x => x.n); if (n > mejor + 1) { mejor = n; f.SetValue(p, w); Console.WriteLine($"{f.Name}={w:F2} -> {n:F0}"); }
            }
            if (mejor - antes < 3 && ronda > 0) break;
        }
        Console.WriteLine(string.Join(" ", campos.Select(f => FormattableString.Invariant($"--set {f.Name}={f.GetValue(p):F2}"))));
    }
}
