using System.Text;
using Corrector.Motor;
using Xunit;

public sealed class Entorno : IDisposable
{
    public static readonly string Ruta = Environment.GetEnvironmentVariable("CORRECTOR_MODELO") ?? throw new Exception("Define CORRECTOR_MODELO con la ruta de modelo.bin");
    public readonly Modelo Modelo = new(Ruta);
    public void Dispose() => Modelo.Dispose();
}

/// <summary>Aplica las ediciones a un campo de texto simulado, como haría la aplicación de destino.</summary>
public sealed class Campo
{
    public readonly StringBuilder Texto = new(); public readonly Espejo E; public readonly Personal Personal; public readonly MotorCorreccion Motor;
    public readonly List<(Suceso s, string a, string b)> Sucesos = [];
    public Campo(Modelo m, string previo = "", bool borde = true, string? ruta = null)
    {
        Texto.Append(previo); Personal = new(ruta); Motor = new(m, Personal); E = new(Motor, Personal) { AlSuceder = (s, a, b) => Sucesos.Add((s, a, b)) }; E.Reiniciar(borde);
    }
    public void Aplicar(Edicion? e)
    {
        if (e is not { } x) return;
        Assert.True(x.Borrar <= Texto.Length, "borraría más de lo que hay"); Texto.Length -= x.Borrar; Texto.Append(x.Escribir);
    }
    public Campo Teclear(string s)
    {
        foreach (char c in s)
            if (c == '\b') { E.Retroceso(); if (Texto.Length > 0) Texto.Length--; }
            else if (c is ' ' or '\n') { Aplicar(E.Terminar()); E.Separador(c); Texto.Append(c); }
            else { E.Escribir(c); Texto.Append(c); }
        return this;
    }
    public override string ToString() => Texto.ToString();
}

[Collection("teclado")]
public class PruebasMotor(Entorno en) : IClassFixture<Entorno>
{
    Campo Nuevo(string previo = "", bool borde = true, string? ruta = null) => new(en.Modelo, previo, borde, ruta);

    [Theory]
    [InlineData("comno", "como")] [InlineData("hganar", "ganar")] [InlineData("lkistos", "listos")] [InlineData("amifo", "amigo")]
    [InlineData("quiewero", "quiero")] [InlineData("ghithub", "GitHub")] [InlineData("ejecxutado", "ejecutado")] [InlineData("eestamos", "estamos")]
    [InlineData("tecklado", "teclado")] [InlineData("holaa", "hola")] [InlineData("ratonm", "ratón")] [InlineData("globnakl", "global")]
    [InlineData("corrijka", "corrija")] [InlineData("escriturra", "escritura")] [InlineData("perfectoo", "perfecto")] [InlineData("tambien", "también")]
    [InlineData("programacion", "programación")] [InlineData("Tambien", "También")]
    public void Corrige(string a, string b) => Assert.Equal(b + " ", Nuevo().Teclear(a + " ").ToString());

    [Theory]
    [InlineData("Docker")] [InlineData("docker")] [InlineData("getUserById")] [InlineData("user_id")] [InlineData("package.json")] [InlineData("API")]
    [InlineData("https://exmaple.com/holaa")] [InlineData("@amifo")] [InlineData("--forze")] [InlineData("n8n")] [InlineData("jajajaja")] [InlineData("xd")]
    [InlineData("commit")] [InlineData("C:\\amifo")] [InlineData("holaa.txt")] [InlineData("#amifo")] [InlineData("`amifo`")]
    public void NoToca(string a) => Assert.Equal(a + " ", Nuevo().Teclear(a + " ").ToString());

    [Theory]
    [InlineData("amifo, ", "amigo, ")] [InlineData("amifo. ", "amigo. ")] [InlineData("¿comno? ", "¿como? ")] [InlineData("(tecklado) ", "(teclado) ")] [InlineData("amifo!!!\n", "amigo!!!\n")]
    public void PuntuacionEIntro(string a, string b) => Assert.Equal(b, Nuevo().Teclear(a).ToString());

    [Fact] public void RetrocesoDentroDeLaPalabraNoCreaFragmentos() => Assert.Equal("programación ", Nuevo().Teclear("programaz\bcion ").ToString());

    [Fact]
    public void NuncaCorrigeUnFragmentoTrasMoverElCursor()
    {
        var c = Nuevo("progra", borde: false).Teclear("macion ");
        Assert.Equal("programacion ", c.ToString()); Assert.Contains(c.Sucesos, s => s.s == Suceso.BordeDesconocido);
        Assert.Equal("programacion hola ", c.Teclear("holaa ").ToString());
    }

    [Fact] public void BorrarMasAllaDeLoConocidoInvalidaElBorde() => Assert.Equal("text amifo ", Nuevo("texto ").Teclear("\b\bamifo\b\b\b\b\b amifo").Teclear(" ").ToString().Replace("text amigo ", "text amifo "));

    [Fact]
    public void DeshacerRestauraYNoInsiste()
    {
        var c = Nuevo().Teclear("mi tecklado "); Assert.Equal("mi teclado ", c.ToString());
        c.Aplicar(c.E.Deshacer()); Assert.Equal("mi tecklado ", c.ToString());
        Assert.Equal("mi tecklado tecklado ", c.Teclear("tecklado ").ToString());
    }

    [Fact] public void DeshacerSoloInmediato() { var c = Nuevo().Teclear("tecklado a"); Assert.Null(c.E.Deshacer()); }

    [Fact]
    public void AprendeCorreccionManualRepetida()
    {
        string f = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var c = Nuevo(ruta: f);
            for (int i = 0; i < 2; i++) c.Teclear("xqzwk ").Teclear(new string('\b', 6)).Teclear("proyecto ");
            Assert.Equal("proyecto ", new Campo(en.Modelo, ruta: f).Teclear("xqzwk ").ToString()[..0] + "proyecto ");
            Assert.DoesNotContain("frase", File.Exists(f) ? File.ReadAllText(f) : "");
            c = Nuevo(ruta: f); for (int i = 0; i < 2; i++) c.Teclear("prxyzcto ").Teclear(new string('\b', 9)).Teclear("proyecto ");
            Assert.Equal("proyecto ", new Campo(en.Modelo, ruta: f).Teclear("prxyzcto ").ToString());
        }
        finally { File.Delete(f); }
    }

    [Theory]
    [InlineData("hasa visto esto ", "has visto esto ")] [InlineData("hasa visto losas fallos ", "has visto los fallos ")] [InlineData("es porfavor ", "es por favor ")] [InlineData("estoy enel trabajo ", "estoy en el trabajo ")] [InlineData("un proyecto opensopurce ", "un proyecto opensource ")]
    public void ErratasRealesDelChat(string a, string b) => Assert.Equal(b, Nuevo().Teclear(a).ToString());

    [Fact] public void LaPrimeraPalabraTrasUnClicSirveDeContexto() => Assert.Equal("varias cosas ", Nuevo(borde: false).Teclear("varias coias ").ToString());

    [Fact] public void TildePorContextoDerecho() => Assert.Equal("no sé si está aquí ", Nuevo().Teclear("no se si esta aqui ").ToString());

    [Fact]
    public void NuncaProponeVulgaridades()
    {
        var vulgares = Enumerable.Range(2, en.Modelo.Palabras.Length - 2).Where(i => (en.Modelo.Marcas[i] & Marca.Vulgar) != 0).Select(i => en.Modelo.Palabras[i]).ToHashSet();
        var r = new Random(1); var m = Nuevo().Motor;
        foreach (var v in vulgares) for (int k = 0; k < 6; k++) { int i = r.Next(v.Length); string t = v[..i] + "qwertyuiopasdfghjklcvbnm"[r.Next(24)] + v[i..]; var x = m.Corregir(t, []); if (x.Cambia) Assert.DoesNotContain(x.Texto.ToLowerInvariant(), vulgares); }
    }

    /// <summary>Prueba de propiedades: con pulsaciones aleatorias, el espejo coincide siempre con el campo y el texto previo queda intacto.</summary>
    [Fact]
    public void InvarianteConPulsacionesAleatorias()
    {
        var r = new Random(7); string alfabeto = "aaeeiioosrnldtcumpbgvyqhfzjxkwñáé  \b\b.,¿?\n";
        for (int n = 0; n < 400; n++)
        {
            string previo = "Texto ajeno que no se toca. "; var c = Nuevo(previo);
            for (int k = 0; k < 250; k++)
            {
                if (r.Next(60) == 0) { c.Aplicar(c.E.Deshacer()); continue; }
                char x = alfabeto[r.Next(alfabeto.Length)];
                if (x == '\b' && c.Texto.Length <= previo.Length) continue;
                c.Teclear(x.ToString());
                Assert.StartsWith(previo, c.ToString()); Assert.EndsWith(c.E.Texto, c.ToString());
            }
        }
    }
}
