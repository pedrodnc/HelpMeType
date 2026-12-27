using System.Runtime.InteropServices;

namespace Corrector.App;

/// <summary>Lee de Windows qué letra hay en cada tecla física de la distribución activa (QWERTY, AZERTY, QWERTZ, Dvorak…).</summary>
public static unsafe class Distribucion
{
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyExW")] static extern uint MapVirtualKeyEx(uint c, uint tipo, nint hkl);

    /// <summary>Filas de las teclas Q, A y Z por código de escaneo, que no depende de la distribución.</summary>
    public static string[] Filas(nint hkl) => [Fila(0x10, 0x1B, hkl), Fila(0x1E, 0x28, hkl), Fila(0x2C, 0x35, hkl)];

    static string Fila(uint de, uint a, nint hkl)
    {
        var s = new System.Text.StringBuilder();
        for (uint sc = de; sc <= a; sc++) { uint vk = MapVirtualKeyEx(sc, 3, hkl), c = MapVirtualKeyEx(vk, 2, hkl); s.Append((c & 0x80000000) == 0 && c is > 32 and < 0x250 ? char.ToLowerInvariant((char)c) : ' '); }
        return s.ToString();
    }
}
