namespace Corrector.Motor;

/// <summary>
/// Geometría física del teclado: qué letras están en teclas contiguas.
/// Por defecto, QWERTY español; la aplicación la sustituye por la distribución activa en Windows.
/// </summary>
public static class Teclado
{
    /// <summary>Desplazamiento horizontal de cada fila física (Q, A y Z), en teclas.</summary>
    public static readonly double[] Desfase = [0, .25, .75];
    static readonly string[] PorDefecto = ["qwertyuiop", "asdfghjklñ", "zxcvbnm"];
    static volatile bool[,] _vecinas = Calcular(PorDefecto, Desfase);

    /// <param name="filas">Tres filas de letras, de arriba abajo. Un espacio es una tecla sin letra. null = por defecto.</param>
    /// <param name="desfase">Posición de la primera tecla de cada fila.</param>
    /// <returns>false si no tiene letras latinas suficientes; entonces se usa la geometría por defecto.</returns>
    public static bool Establecer(string[]? filas, double[]? desfase = null)
    {
        bool latina = filas != null && "abcdefghijklmnopqrstuvwxyz".Count(c => filas.Any(f => f.Contains(c))) >= 24;
        _vecinas = latina ? Calcular(filas!, desfase ?? Desfase) : Calcular(PorDefecto, Desfase); return latina;
    }

    static bool[,] Calcular(string[] filas, double[] desfase)
    {
        var v = new bool[256, 256]; var pos = new Dictionary<char, (double x, int y)>();
        for (int y = 0; y < filas.Length; y++)
            for (int x = 0; x < filas[y].Length; x++) { char c = char.ToLowerInvariant(filas[y][x]); if (char.IsLetter(c) && c < 256 && Base(c) == c) pos.TryAdd(c, (x + desfase[y], y)); }
        foreach (var (a, pa) in pos)
            foreach (var (b, pb) in pos)
                if (a != b && Math.Abs(pa.y - pb.y) <= 1 && Math.Abs(pa.x - pb.x) <= 1.05) v[a, b] = true;
        return v;
    }

    public static bool SonVecinas(char a, char b)
    {
        a = Base(a); b = Base(b);
        return a < 256 && b < 256 && _vecinas[a, b];
    }

    /// <summary>Quita tilde y diéresis; conserva la ñ, que tiene tecla propia.</summary>
    public static char Base(char c) => c switch
    {
        'á' => 'a', 'é' => 'e', 'í' => 'i', 'ó' => 'o', 'ú' => 'u', 'ü' => 'u',
        'Á' => 'A', 'É' => 'E', 'Í' => 'I', 'Ó' => 'O', 'Ú' => 'U', 'Ü' => 'U', _ => c
    };

    public static string SinTildes(string s) => string.Create(s.Length, s, (d, o) => { for (int i = 0; i < d.Length; i++) d[i] = Base(o[i]); });
}
