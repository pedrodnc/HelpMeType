namespace Corrector.Motor;

/// <summary>Geometría física de un teclado QWERTY español. Las filas están desplazadas 0 / 0,25 / 0,75 teclas.</summary>
public static class Teclado
{
    static readonly string[] Filas = ["qwertyuiop", "asdfghjklñ", "zxcvbnm"];
    static readonly double[] Desfase = [0, .25, .75];
    static readonly bool[,] Vecinas = new bool[256, 256];

    static Teclado()
    {
        var pos = new Dictionary<char, (double x, int y)>();
        for (int y = 0; y < Filas.Length; y++)
            for (int x = 0; x < Filas[y].Length; x++) pos[Filas[y][x]] = (x + Desfase[y], y);
        foreach (var (a, pa) in pos)
            foreach (var (b, pb) in pos)
                if (a != b && Math.Abs(pa.y - pb.y) <= 1 && Math.Abs(pa.x - pb.x) <= 1.05) Vecinas[a, b] = true;
    }

    public static bool SonVecinas(char a, char b)
    {
        a = Base(a); b = Base(b);
        return a < 256 && b < 256 && Vecinas[a, b];
    }

    /// <summary>Quita tilde y diéresis; conserva la ñ, que tiene tecla propia.</summary>
    public static char Base(char c) => c switch
    {
        'á' => 'a', 'é' => 'e', 'í' => 'i', 'ó' => 'o', 'ú' => 'u', 'ü' => 'u',
        'Á' => 'A', 'É' => 'E', 'Í' => 'I', 'Ó' => 'O', 'Ú' => 'U', 'Ü' => 'U', _ => c
    };

    public static string SinTildes(string s) => string.Create(s.Length, s, (d, o) => { for (int i = 0; i < d.Length; i++) d[i] = Base(o[i]); });
}
