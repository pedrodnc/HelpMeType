// Construye modelo.bin.  Uso: Construir <lexico_bruto.tsv> <corpus_es.gz> <corpus_en.gz> <salida> [mín. bigramas] [mín. trigramas]
using System.IO.Compression;
using System.Text;
using Corrector.Motor;

var filas = File.ReadLines(args[0]).Select(l => l.Split('\t')).ToList();
var util = new List<(string w, int es, int en, int f, string c)>();
foreach (var p in filas)
{
    int es = (int)(float.Parse(p[1]) * 100), en = (int)(float.Parse(p[2]) * 100), f = int.Parse(p[3]); int z = Math.Max(es, en);
    // Válidas según Hunspell, o no verificadas pero muy frecuentes (marcas, nombres): estas nunca son destino.
    if ((f & 31) != 0 || z >= 300) util.Add((p[0], es, en, f, p[4]));
}
util = util.OrderByDescending(x => (x.f & 31) != 0).ThenByDescending(x => Math.Max(x.es, x.en)).Take((1 << Modelo.BitsPalabra) - 2).ToList();
util.Insert(0, ("<unk>", 0, 0, 0, "")); util.Insert(1, ("<s>", 0, 0, 0, ""));
var id = new Dictionary<string, int>(); for (int i = 0; i < util.Count; i++) id[util[i].w] = i;
Console.WriteLine($"léxico: {util.Count}");

int mb = args.Length > 4 ? int.Parse(args[4]) : 30, mt = args.Length > 5 ? int.Parse(args[5]) : 50;
var gramas = new List<ulong>();
var tareas = new[] { Task.Run(() => Contar(args[1], 0, mb, mt)), Task.Run(() => Contar(args[2], 1, mb, mt)) };
foreach (var t in tareas) gramas.AddRange(t.Result);
var g = gramas.ToArray(); Array.Sort(g);
using (var o = new BinaryWriter(File.Create(args[3])))
{
    var sb = new StringBuilder(); foreach (var x in util) sb.Append($"{x.w}\t{x.es}\t{x.en}\t{x.f}\t{x.c}\n");
    var texto = Encoding.UTF8.GetBytes(sb.ToString());
    o.Write(Modelo.Magia); o.Write(util.Count); o.Write((long)g.Length); o.Write(32L + 8L * g.Length); o.Write(texto.Length); o.Write(0);
    foreach (var x in g) o.Write(x);
    o.Write(texto);
}
Console.WriteLine($"n-gramas: {g.Length}  tamaño: {new FileInfo(args[3]).Length >> 20} MB");

List<ulong> Contar(string ruta, int idioma, int minBi, int minTri)
{
    var tri = new List<ulong>(200_000_000); var sb = new StringBuilder();
    using var r = new StreamReader(new GZipStream(File.OpenRead(ruta), CompressionMode.Decompress), Encoding.UTF8);
    var alt = id.GetAlternateLookup<ReadOnlySpan<char>>(); Span<char> tk = stackalloc char[64];
    try
    {
        while (r.ReadLine() is { } l)
        {
            int a = Modelo.Unk, b = Modelo.Inicio, n = 0;
            for (int i = 0; i <= l.Length; i++)
            {
                char c = i < l.Length ? char.ToLowerInvariant(l[i]) : '\n';
                if (char.IsLetter(c) || (c == '\'' && n > 0)) { if (n < 63) tk[n++] = c; continue; }
                if (n > 0)
                {
                    int w = alt.TryGetValue(tk[..n], out int v) ? v : 0; n = 0;
                    tri.Add(((ulong)a << 36) | ((ulong)b << 18) | (uint)w); a = b; b = w;
                }
                if (c is '.' or '?' or '!' or '¿' or '¡' or '\n' or ':' or '…') { a = Modelo.Unk; b = Modelo.Inicio; }
            }
        }
    }
    catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { Console.WriteLine("gz truncado (esperado)"); }
    var t = tri.ToArray(); tri = null!; Console.WriteLine($"idioma {idioma}: {t.Length:N0} tokens"); Array.Sort(t);
    var bi = new ulong[t.Length]; const ulong M36 = (1UL << 36) - 1; for (int i = 0; i < t.Length; i++) bi[i] = t[i] & M36; Array.Sort(bi);
    var s = new List<ulong>(); const int M18 = (1 << 18) - 1;
    // Bigramas P(w3|w2) con descuento absoluto
    Agrupar(bi, 18, (h, w, c, tot) => { if (c >= minBi && h > 0 && w > 0) s.Add(Modelo.Empaquetar(idioma, 0, (int)h, w, (c - .5) / tot)); });
    Agrupar(t, 18, (h, w, c, tot) => { int a = (int)(h >> 18), b = (int)(h & M18); if (c >= minTri && a > 0 && b > 0 && w > 0) s.Add(Modelo.Empaquetar(idioma, a, b, w, (c - .7) / tot)); });
    return s;
}
static void Agrupar(ulong[] v, int bits, Action<ulong, int, int, int> f)
{
    for (int i = 0; i < v.Length;)
    {
        ulong h = v[i] >> bits; int j = i; while (j < v.Length && v[j] >> bits == h) j++;
        for (int k = i; k < j;) { int q = k; while (q < j && v[q] == v[k]) q++; f(h, (int)(v[k] & ((1UL << bits) - 1)), q - k, j - i); k = q; }
        i = j;
    }
}
