using System.Runtime.InteropServices;
using Corrector.App;
using Corrector.Motor;
using Xunit;

[Collection("teclado")]
public class PruebasTeclado
{
    [DllImport("user32.dll", EntryPoint = "LoadKeyboardLayoutW", CharSet = CharSet.Unicode)] static extern nint LoadKeyboardLayout(string id, uint f);
    [DllImport("user32.dll")] static extern bool UnloadKeyboardLayout(nint h);

    /// <summary>Lee distribuciones reales de Windows. Solo en CI: cargarlas altera la lista de teclados de la sesión.</summary>
    [Theory]
    [InlineData("0000040C", "azertyuiop", "qsdfghjklm", "wxcvbn")]
    [InlineData("00000407", "qwertzuiop", "asdfghjkl", "yxcvbnm")]
    [InlineData("00010409", "   pyfgcrl", "aoeuidhtns", " qjkxbmwvz")]
    [InlineData("0000040A", "qwertyuiop", "asdfghjklñ", "zxcvbnm")]
    public void LeeLaDistribucionDeWindows(string id, string a, string b, string c)
    {
        if (Environment.GetEnvironmentVariable("CI") is null) return;
        nint h = LoadKeyboardLayout(id, 0x80); Assert.NotEqual(0, h);
        try
        {
            var f = Distribucion.Filas(h); string L(string s) => new(s.Select(x => char.IsAsciiLetter(x) || x == 'ñ' ? x : ' ').ToArray());
            Assert.StartsWith(a, L(f[0])); Assert.StartsWith(b, L(f[1])); Assert.StartsWith(c, L(f[2]));
        }
        finally { UnloadKeyboardLayout(h); }
    }

    [Fact]
    public void LasVecinasDependenDeLaDistribucion()
    {
        try
        {
            Assert.True(Teclado.SonVecinas('q', 'w')); Assert.False(Teclado.SonVecinas('a', 'z') && Teclado.SonVecinas('p', 'y'));
            Assert.True(Teclado.Establecer(["azertyuiop", "qsdfghjklm", "wxcvbn"])); Assert.True(Teclado.SonVecinas('a', 'z')); Assert.True(Teclado.SonVecinas('l', 'm'));
            Assert.True(Teclado.Establecer(["   pyfgcrl", "aoeuidhtns", " qjkxbmwvz"])); Assert.True(Teclado.SonVecinas('p', 'y')); Assert.False(Teclado.SonVecinas('q', 'w'));
            Assert.False(Teclado.Establecer(["йцукенгшщз", "фывапролдж", "ячсмитьбю"])); Assert.True(Teclado.SonVecinas('q', 'w')); // no latina: geometría por defecto
        }
        finally { Teclado.Establecer(null); }
    }
}
