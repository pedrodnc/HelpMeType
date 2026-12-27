using System.IO.MemoryMappedFiles;
using System.Text;

namespace Corrector.Motor;

[Flags]
public enum Marca : byte { Ninguna = 0, Espanol = 1, Ingles = 2, Propio = 4, Tecnico = 8, Coloquial = 16, Vulgar = 32 }

/// <summary>
/// Léxico + n-gramas en un único archivo proyectado en memoria.
/// Cada n-grama ocupa 8 bytes: idioma(1) | w1(18) | w2(18) | w3(18) | log-probabilidad cuantizada(9).
/// </summary>
public sealed unsafe class Modelo : IDisposable
{
    public const uint Magia = 0x33524F43; // "COR3"
    public const int BitsPalabra = 18, BitsProb = 9, Unk = 0, Inicio = 1;
    public const float EscalaProb = 60f; // 1/60 de década; alcance 8,5 décadas

    readonly MemoryMappedFile _mm; readonly MemoryMappedViewAccessor _vista; readonly byte* _base;
    readonly ulong* _gramas; readonly long _numGramas;
    readonly int[] _indice = new int[(1 << 20) + 1];
    public readonly string[] Palabras; public readonly string?[] Canonica;
    public readonly float[] LogEs, LogEn; public readonly Marca[] Marcas;
    readonly Dictionary<string, int> _id;

    // Trie compacto: los hijos de un nodo son consecutivos.
    public readonly char[] NodoLetra; public readonly int[] NodoHijo; public readonly byte[] NodoNumHijos; public readonly int[] NodoPalabra;

    public Modelo(string ruta)
    {
        _mm = MemoryMappedFile.CreateFromFile(ruta, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        _vista = _mm.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        byte* p = null; _vista.SafeMemoryMappedViewHandle.AcquirePointer(ref p); _base = p;
        if (*(uint*)p != Magia) throw new InvalidDataException("modelo.bin no válido");
        int n = *(int*)(p + 4); _numGramas = *(long*)(p + 8); long posTexto = *(long*)(p + 16); int largoTexto = *(int*)(p + 24);
        _gramas = (ulong*)(p + 32);
        Palabras = new string[n]; Canonica = new string?[n]; LogEs = new float[n]; LogEn = new float[n]; Marcas = new Marca[n];
        _id = new Dictionary<string, int>(n);
        using var lector = new StreamReader(new UnmanagedMemoryStream(p + posTexto, largoTexto), Encoding.UTF8);
        for (int i = 0; i < n; i++)
        {
            var c = lector.ReadLine()!.Split('\t');
            Palabras[i] = c[0]; LogEs[i] = int.Parse(c[1]) / 100f - 9; LogEn[i] = int.Parse(c[2]) / 100f - 9;
            Marcas[i] = (Marca)byte.Parse(c[3]); Canonica[i] = c[4].Length > 0 ? c[4] : null; _id[c[0]] = i;
        }
        // Índice por los 20 bits altos de la clave de 55 bits: reduce la búsqueda binaria.
        long g = 0;
        for (int b = 0; b <= 1 << 20; b++) { while (g < _numGramas && (int)(_gramas[g] >> 44) < b) g++; _indice[b] = (int)g; }
        (NodoLetra, NodoHijo, NodoNumHijos, NodoPalabra) = CrearTrie();
    }

    public int Id(string minusculas) => _id.TryGetValue(minusculas, out int i) ? i : Unk;

    static ulong Clave(int idioma, int w1, int w2, int w3) => ((ulong)idioma << 54) | ((ulong)w1 << 36) | ((ulong)w2 << 18) | (uint)w3;

    /// <summary>Codifica un n-grama. Los bigramas usan w1 = Unk.</summary>
    public static ulong Empaquetar(int idioma, int w1, int w2, int w3, double prob)
        => (Clave(idioma, w1, w2, w3) << BitsProb) | (uint)Math.Clamp((int)Math.Round(-Math.Log10(prob) * EscalaProb), 0, 511);

    double Buscar(int idioma, int w1, int w2, int w3)
    {
        ulong k = Clave(idioma, w1, w2, w3); int b = (int)(k >> 35);
        long lo = _indice[b], hi = _indice[b + 1] - 1;
        while (lo <= hi)
        {
            long m = (lo + hi) >> 1; ulong v = _gramas[m] >> BitsProb;
            if (v == k) return Math.Pow(10, -(double)(_gramas[m] & 511) / EscalaProb);
            if (v < k) lo = m + 1; else hi = m - 1;
        }
        return 0;
    }

    /// <summary>P(w | w1 w2) en un idioma (0 = es, 1 = en), interpolando 3-, 2- y 1-gramas.</summary>
    public double Prob(int idioma, int w1, int w2, int w)
    {
        double p = 0.12 * Math.Pow(10, idioma == 0 ? LogEs[w] : LogEn[w]);
        if (w2 != Unk)
        {
            p += 0.38 * Buscar(idioma, Unk, w2, w);
            if (w1 != Unk) p += 0.50 * Buscar(idioma, w1, w2, w);
        }
        return p;
    }

    (char[], int[], byte[], int[]) CrearTrie()
    {
        var orden = Enumerable.Range(2, Palabras.Length - 2).Where(i => (Marcas[i] & (Marca)31) != 0 && Palabras[i].All(char.IsLetter)).ToArray();
        Array.Sort(orden, (a, b) => string.CompareOrdinal(Palabras[a], Palabras[b]));
        var letra = new List<char> { '\0' }; var hijo = new List<int> { 0 }; var num = new List<byte> { 0 }; var pal = new List<int> { -1 };
        var cola = new Queue<(int nodo, int ini, int fin, int prof)>(); cola.Enqueue((0, 0, orden.Length, 0));
        while (cola.TryDequeue(out var t))
        {
            int i = t.ini;
            if (i < t.fin && Palabras[orden[i]].Length == t.prof) pal[t.nodo] = orden[i++];
            hijo[t.nodo] = letra.Count; byte cuenta = 0;
            while (i < t.fin)
            {
                char c = Palabras[orden[i]][t.prof]; int j = i;
                while (j < t.fin && Palabras[orden[j]][t.prof] == c) j++;
                letra.Add(c); hijo.Add(0); num.Add(0); pal.Add(-1); cuenta++;
                cola.Enqueue((letra.Count - 1, i, j, t.prof + 1)); i = j;
            }
            num[t.nodo] = cuenta;
        }
        return (letra.ToArray(), hijo.ToArray(), num.ToArray(), pal.ToArray());
    }

    public void Dispose() { _vista.SafeMemoryMappedViewHandle.ReleasePointer(); _vista.Dispose(); _mm.Dispose(); }
}
