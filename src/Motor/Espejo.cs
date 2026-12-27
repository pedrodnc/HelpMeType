using System.Text;

namespace Corrector.Motor;

/// <summary>Sustitución que hay que inyectar: borrar <see cref="Borrar"/> caracteres y escribir <see cref="Escribir"/>.</summary>
public readonly record struct Edicion(int Borrar, string Escribir);

public enum Suceso { Palabra, Corregida, TildeRevisada, SinCambio, Dudosa, Protegida, BordeDesconocido, NoAnalizable, Deshecha, Aprendida }

/// <summary>
/// Copia del texto que el usuario ha escrito desde el último punto de sincronización (clic, flechas, cambio de foco…).
/// Invariante: solo se borran caracteres presentes en esta copia, es decir, tecleados por el usuario o por el corrector.
/// No conoce Windows: se prueba de forma aislada.
/// </summary>
public sealed class Espejo(MotorCorreccion motor, Personal personal)
{
    const int Tope = 600, Conservar = 300;
    readonly StringBuilder _t = new();
    bool _borde;                 // ¿sabemos que a la izquierda de _t no hay una palabra a medias?
    int _pos0;                   // posición absoluta del primer carácter de _t
    (string antes, string despues, List<(string de, string a)> pares)? _ultima;
    (int pos, string escrita)? _edicion;            // palabra ya terminada en la que el usuario ha vuelto a entrar
    (int pos, string escrita, string final)? _previa; // última palabra terminada, tal como se tecleó

    public bool AprenderManuales = true;
    public Action<Suceso, string, string>? AlSuceder;
    public string Texto => _t.ToString();
    public bool BordeConocido => _borde;
    public bool PuedeDeshacer => _ultima != null;

    /// <summary>El cursor puede haberse movido. <paramref name="borde"/> = true si se sabe que está al principio de una palabra.</summary>
    public void Reiniciar(bool borde) { _pos0 += _t.Length + 1; _t.Clear(); _borde = borde; _ultima = null; _edicion = null; _previa = null; }

    /// <summary>La sonda de accesibilidad ha confirmado qué hay a la izquierda. Solo vale si aún no se ha tecleado nada.</summary>
    public void ConfirmarBorde(bool borde) { if (_t.Length == 0) _borde = borde; }

    public void Escribir(char c)
    {
        _ultima = null; _t.Append(c);
        if (_t.Length > Tope)
        {
            int corte = _t.Length - Conservar; while (corte < _t.Length && !char.IsWhiteSpace(_t[corte])) corte++;
            _t.Remove(0, corte); _pos0 += corte; _borde = true;
        }
    }

    public void Retroceso()
    {
        _ultima = null;
        if (_t.Length == 0) { _borde = false; return; }
        _t.Length--;
        // Al entrar otra vez en la última palabra terminada se recuerda para aprender de la corrección manual.
        if (_previa is { } p && _t.Length > 0 && !char.IsWhiteSpace(_t[^1]) && InicioFicha() + _pos0 == p.pos) { _edicion ??= (p.pos, p.final); _previa = null; }
    }

    int InicioFicha() { int i = _t.Length; while (i > 0 && !char.IsWhiteSpace(_t[i - 1])) i--; return i; }

    /// <summary>
    /// Se va a escribir un espacio o Intro. Devuelve la edición que hay que aplicar ANTES del separador, o null.
    /// El llamador debe inyectarla y confirmar con <see cref="Separador"/>.
    /// </summary>
    public Edicion? Terminar()
    {
        _ultima = null;
        int ini = InicioFicha(); if (ini == _t.Length) return null;
        if (ini == 0 && !_borde) { Avisar(Suceso.BordeDesconocido); return null; }
        string ficha = _t.ToString(ini, _t.Length - ini);
        int a = 0, b = ficha.Length;
        while (a < b && "¿¡(\"'«“‘[*_-".Contains(ficha[a])) a++;
        while (b > a && ".,;:!?)\"'»”’…]*_".Contains(ficha[b - 1])) b--;
        if (a == b) return null;
        // «hola,que»: se analiza solo lo que sigue a la coma. Puntos, barras, guiones, @, dígitos… protegen toda la ficha.
        int coma = ficha.LastIndexOf(',', b - 1, b - a); if (coma >= 0) a = coma + 1;
        string palabra = ficha[a..b];
        Avisar(Suceso.Palabra);
        if (ficha[0] is '-' or '/' or '@' or '#' or '\\' || !MotorCorreccion.EsAnalizable(palabra)) { Avisar(Suceso.NoAnalizable, palabra); Recordar(ini, ficha, ficha); return null; }

        if (_edicion is { } e && e.pos == ini + _pos0) Aprender(e.escrita, palabra);
        _edicion = null;

        var (ctx, inicio, pIni, pPalabra) = Contexto(ini);
        if (a > 0 && ficha[0] is '¿' or '¡') { ctx.Clear(); inicio = true; pPalabra = null; }
        var r = motor.Corregir(palabra, ctx, inicio);
        Avisar(r.Cambia ? Suceso.Corregida : r.Motivo switch { Motivo.Dudosa or Motivo.SinCandidatos => Suceso.Dudosa, Motivo.Protegida => Suceso.Protegida, _ => Suceso.SinCambio }, palabra, r.Cambia ? r.Texto : r.Candidato ?? "");
        var pares = new List<(string, string)>(); if (r.Cambia) pares.Add((palabra, r.Texto));
        int desde = ini; string nuevo = ficha[..a] + r.Texto + ficha[b..];

        // Con esta palabra como contexto derecho se revisa la tilde de la anterior (él/el, está/esta…).
        if (pPalabra != null && a == 0 && _previa is { } prev && prev.pos == pIni + _pos0)
        {
            string escritaAntes = prev.escrita.Equals(prev.final, StringComparison.Ordinal) ? pPalabra : prev.escrita;
            var antes = ctx.Take(ctx.Count - 1).ToList(); string sigue = r.Texto.Split(' ')[0];
            if ((motor.RevisarAnterior(escritaAntes, pPalabra, antes, sigue) ?? motor.Reconsiderar(escritaAntes, pPalabra, antes, sigue)) is { } rev)
            {
                Avisar(Suceso.TildeRevisada, pPalabra, rev); pares.Add((pPalabra, rev));
                nuevo = rev + _t.ToString(pIni + pPalabra.Length, ini - pIni - pPalabra.Length) + nuevo; desde = pIni;
            }
        }
        string viejo = _t.ToString(desde, _t.Length - desde);
        Recordar(ini, palabra, r.Texto);
        if (viejo == nuevo) return null;
        _t.Length = desde; _t.Append(nuevo); _ultima = (viejo, nuevo, pares);
        return Minima(viejo, nuevo);
    }

    void Recordar(int ini, string escrita, string final) => _previa = (ini + _pos0, escrita, final);

    /// <summary>Se ha entregado el separador. Intro abre siempre una posición limpia (mensaje enviado o línea nueva).</summary>
    public void Separador(char c)
    {
        if (c == '\n') { Reiniciar(true); return; }
        var u = _ultima; var p = _previa; Escribir(c); _previa = p;
        if (u is { } x) _ultima = (x.antes + c, x.despues + c, x.pares);
    }

    /// <summary>Deshace la última corrección si no se ha escrito nada después y aprende el rechazo.</summary>
    public Edicion? Deshacer()
    {
        if (_ultima is not { } u) return null;
        _t.Length -= u.despues.Length; _t.Append(u.antes); _ultima = null; _previa = null;
        foreach (var (de, a) in u.pares) { personal.Rechazar(de, a, motor.EsValida(de)); Avisar(Suceso.Deshecha, de, a); }
        return Minima(u.despues, u.antes);
    }

    void Aprender(string antes, string ahora)
    {
        antes = antes.Trim('.', ',', ';', ':', '!', '?', ')', '"');
        if (!AprenderManuales || antes == ahora || antes.Length < 3 || !MotorCorreccion.EsAnalizable(antes) || motor.EsValida(antes) || !motor.EsValida(ahora)) return;
        if (Distancia(antes.ToLowerInvariant(), ahora.ToLowerInvariant()) > Math.Max(2, antes.Length / 2)) return;
        personal.Aprender(antes, ahora); Avisar(Suceso.Aprendida, antes, ahora);
    }

    /// <summary>Palabras anteriores de la misma frase (máx. 10) y posición de la inmediatamente anterior si está separada por un solo espacio.</summary>
    (List<string> ctx, bool inicio, int pIni, string? pPalabra) Contexto(int fin)
    {
        var l = new List<string>(); int i = fin, pIni = -1; string? pPal = null; bool inicio = true;
        while (l.Count < 10)
        {
            int e = i; while (e > 0 && char.IsWhiteSpace(_t[e - 1])) { if (_t[e - 1] == '\n') return Dar(); e--; }
            if (e == 0) { inicio = _borde; break; }
            int s = e; while (s > 0 && !char.IsWhiteSpace(_t[s - 1])) s--;
            bool dudoso = s == 0 && !_borde; // puede ser media palabra: sirve de contexto, pero no se toca
            string f = _t.ToString(s, e - s); if (f[^1] is '.' or '!' or '?' or ':' or '…') break;
            string p = f.Trim('¿', '¡', '(', '"', '\'', ',', ';', ')', '*', '«', '»');
            if (l.Count == 0 && p == f && i - e == 1 && !dudoso) { pIni = s; pPal = p; }
            l.Add(p.Length > 0 ? p : "<unk>"); if (dudoso) { inicio = false; break; } if (f[0] is '¿' or '¡') break; i = s;
        }
        if (l.Count == 10) inicio = false;
        return Dar();
        (List<string>, bool, int, string?) Dar() { l.Reverse(); return (l, inicio, pIni, pPal); }
    }

    static Edicion Minima(string viejo, string nuevo)
    {
        int k = 0; while (k < viejo.Length && k < nuevo.Length && viejo[k] == nuevo[k]) k++;
        return new(viejo.Length - k, nuevo[k..]);
    }

    static int Distancia(string a, string b)
    {
        var f = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++) { int d = f[0]; f[0] = i; for (int j = 1; j <= b.Length; j++) { int x = Math.Min(Math.Min(f[j], f[j - 1]) + 1, d + (a[i - 1] == b[j - 1] ? 0 : 1)); d = f[j]; f[j] = x; } }
        return f[^1];
    }

    void Avisar(Suceso s, string a = "", string b = "") => AlSuceder?.Invoke(s, a, b);
}
