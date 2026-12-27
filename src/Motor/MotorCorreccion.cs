namespace Corrector.Motor;

public enum Nivel { Prudente, Normal, Agresivo }

public enum Motivo { SinCambio, Corregida, Protegida, Conocida, Dudosa, SinCandidatos, Personal, Abreviatura, Rechazada }

public readonly record struct Resultado(string Texto, Motivo Motivo, double Margen, string? Candidato = null)
{
    public bool Cambia => Motivo is Motivo.Corregida or Motivo.Personal or Motivo.Abreviatura;
}

/// <summary>Parámetros del canal de error y de decisión (unidades: décadas, log10). Ajustados con evaluacion/dev.jsonl.</summary>
public sealed class Parametros
{
    public float FaltaTilde = .15f, SobraTilde = 1.8f, Duplicada = 1.02f, SobraVecina = 1.1f, SobraOtra = 2.4f;
    public float CambiaVecina = 1.5f, CambiaOtra = 3.5f, Falta = 1.42f, FaltaDoble = 1.2f, FaltaH = 1.2f, Permuta = 1.3f;
    public double PesoContexto = .7, Desconocida = -8.8, DescuentoFrecuencia = .6, BonoMayuscula = .5;
    public double Umbral = 1.0, UmbralTilde = .4, UmbralReal = 2.85, UmbralRara = 1.35, UmbralRival = .35, ExtraCorta = .5, PorLetra = .5, ExtraSiguiente = .2, CosteUnion = 2.6;
}

public sealed class MotorCorreccion(Modelo m, Personal personal, Parametros? parametros = null)
{
    public readonly Parametros P = parametros ?? new();
    public Nivel Nivel = Nivel.Normal;
    /// <summary>null = automático; 0 = español; 1 = inglés.</summary>
    public int? IdiomaFijo;
    /// <summary>Idioma que se supone al empezar una frase, antes de tener contexto: positivo = español, negativo = inglés.</summary>
    public double IdiomaInicial = .7;
    public Modelo Modelo => m;
    const int MaxLargo = 24, MaxProf = 30;

    readonly float[][] _filas = Enumerable.Range(0, MaxProf + 1).Select(_ => new float[MaxLargo + 2]).ToArray();
    readonly float[] _sobra = new float[MaxLargo + 2];
    readonly char[] _camino = new char[MaxProf + 1];
    readonly List<(int id, float coste)> _cand = new(256);
    string _w = ""; float _cota;

    double Ajuste => Nivel switch { Nivel.Prudente => .8, Nivel.Agresivo => -.45, _ => 0 };

    /// <summary>Solo se analizan palabras formadas por letras, sin mayúsculas internas ni siglas.</summary>
    public static bool EsAnalizable(string w)
    {
        if (w.Length is 0 or > MaxLargo) return false;
        for (int i = 0; i < w.Length; i++) if (!char.IsLetter(w[i]) || (i > 0 && char.IsUpper(w[i]))) return false;
        return true;
    }

    /// <param name="contexto">Palabras anteriores de la misma frase, de más antigua a más reciente.</param>
    /// <param name="inicioConocido">true si se sabe que la primera palabra del contexto abre la frase.</param>
    public Resultado Corregir(string palabra, IReadOnlyList<string> contexto, bool inicioConocido = true, string? siguiente = null)
    {
        var no = new Resultado(palabra, Motivo.SinCambio, 0);
        if (!EsAnalizable(palabra)) return no with { Motivo = Motivo.Protegida };
        string w = palabra.ToLowerInvariant();
        if (personal.Protegidas.Contains(w)) return no with { Motivo = Motivo.Protegida };
        if (personal.Regla(w) is { } regla) return new(Caja(palabra, regla, null), Motivo.Personal, 9);

        int id = m.Id(w); var marca = m.Marcas[id];
        if (id > Modelo.Inicio && (marca & (Marca.Tecnico | Marca.Coloquial)) != 0) return no with { Motivo = Motivo.Conocida };
        if (EsRisa(w)) return no with { Motivo = Motivo.Protegida };

        int w2 = contexto.Count > 0 ? m.Id(contexto[^1].ToLowerInvariant()) : inicioConocido ? Modelo.Inicio : Modelo.Unk;
        int w1 = contexto.Count > 1 ? m.Id(contexto[^2].ToLowerInvariant()) : contexto.Count == 1 && inicioConocido ? Modelo.Inicio : Modelo.Unk;
        double pes = ProbEspanol(contexto);
        int sig = siguiente is null ? Modelo.Unk : m.Id(siguiente.ToLowerInvariant());

        bool mayuscula = char.IsUpper(palabra[0]);
        if (w == "q" && !mayuscula && pes > .5)
        {
            int que = m.Id("que"), qué = m.Id("qué");
            bool tilde = Puntuar(qué, w1, w2, pes, sig) > Puntuar(que, w1, w2, pes, sig) + .3;
            return new(tilde ? "qué" : "que", Motivo.Abreviatura, 1);
        }
        if (w.Length < 2) return no;

        bool valida = id > Modelo.Inicio && (marca & (Marca)31) != 0;
        double original;
        if (valida) original = Puntuar(id, w1, w2, pes, sig);
        else
        {
            original = P.Desconocida - P.PorLetra * Math.Max(0, w.Length - 7); // cuanto más larga, menos probable que sea una palabra real desconocida
            if (id > Modelo.Inicio) original = Math.Max(original, Math.Max(m.LogEs[id], m.LogEn[id]) - P.DescuentoFrecuencia);
            if (mayuscula && contexto.Count > 0) original += P.BonoMayuscula;
            if (sig != Modelo.Unk) original -= 3.5; // compensa el factor de la palabra siguiente
        }

        Buscar(w, valida);
        // Una tilde tecleada en una palabra válida es deliberada: no se quita ni se mueve.
        string base0 = Teclado.SinTildes(w); bool conTilde = valida && base0 != w;
        int mejor = -1; double pm = double.NegativeInfinity, segundo = double.NegativeInfinity;
        foreach (var (c, coste) in _cand)
        {
            if (c == id || (m.Marcas[c] & Marca.Vulgar) != 0 || TildesObsoletas.Contains(m.Palabras[c]) || (conTilde && Teclado.SinTildes(m.Palabras[c]) == base0) || personal.Rechazada(w, m.Palabras[c])) continue;
            // En textos en español no se proponen nombres propios salvo que falte solo la tilde.
            double s = Puntuar(c, w1, w2, pes, sig) - coste;
            if ((m.Marcas[c] & (Marca)27) == 0 && !mayuscula) s -= 1.2;
            // «como»/«cómo» no son rivales entre sí: la elección de tilde no hace dudosa la palabra.
            if (s > pm) { if (mejor >= 0 && !MismaBase(mejor, c)) segundo = pm; pm = s; mejor = c; }
            else if (s > segundo && !MismaBase(mejor, c)) segundo = s;
        }
        if (!valida && !mayuscula && sig == Modelo.Unk && Separar(w, w1, w2, pes) is { } par && par.nota > Math.Max(pm, original + P.Umbral + Ajuste) && !personal.Rechazada(w, par.texto))
            return new(par.texto, Motivo.Corregida, par.nota - original);
        if (mejor < 0) return no with { Motivo = valida ? Motivo.Conocida : Motivo.SinCandidatos };

        double margen = pm - original; bool soloTilde = Teclado.SinTildes(m.Palabras[mejor]) == Teclado.SinTildes(w);
        double real = P.UmbralReal;
        if (valida && !soloTilde)
        {
            // Una palabra válida pero rarísima en el idioma de la frase («hols») exige menos evidencia que una corriente.
            double zipf = Math.Log10(pes * Math.Pow(10, m.LogEs[id]) + (1 - pes) * Math.Pow(10, m.LogEn[id])) + 9;
            real = P.UmbralRara + (P.UmbralReal - P.UmbralRara) * Math.Clamp((zipf - 1.5) / 2, 0, 1);
        }
        double umbral = (!valida ? P.Umbral : soloTilde ? P.UmbralTilde : real) + Ajuste;
        if (w.Length <= 4 && !soloTilde && !valida) umbral += P.ExtraCorta;
        if (sig != Modelo.Unk) umbral += P.ExtraSiguiente; // cambiar una palabra ya escrita pide más evidencia
        string texto = Caja(palabra, m.Palabras[mejor], m.Canonica[mejor]);
        if (margen < umbral || (!soloTilde && pm - segundo < P.UmbralRival + Math.Max(0, Ajuste) / 2))
            return new(palabra, valida ? Motivo.Conocida : Motivo.Dudosa, margen, texto);
        return new(texto, Motivo.Corregida, margen);
    }

    /// <summary>
    /// Reconsidera la tilde de la palabra anterior cuando ya se conoce la siguiente («el»/«él», «esta»/«está», «que»/«qué»).
    /// Nunca cambia letras: solo tildes. Devuelve null si no hay nada que cambiar.
    /// </summary>
    public string? RevisarAnterior(string escrita, string actual, IReadOnlyList<string> contexto, string siguiente)
    {
        if (escrita.Length == 0 || !EsAnalizable(actual) || !EsAnalizable(siguiente) || (escrita != actual && escrita != "q")) return null;
        string w = actual.ToLowerInvariant(); if (escrita == actual && Teclado.SinTildes(w) != w) return null;
        int id = m.Id(w), sig = m.Id(siguiente.ToLowerInvariant());
        if (id <= Modelo.Inicio || sig <= Modelo.Inicio || personal.Protegidas.Contains(w)) return null;
        int w2 = contexto.Count > 0 ? m.Id(contexto[^1].ToLowerInvariant()) : Modelo.Inicio, w1 = contexto.Count > 1 ? m.Id(contexto[^2].ToLowerInvariant()) : contexto.Count == 1 ? Modelo.Inicio : Modelo.Unk;
        double pes = ProbEspanol(contexto), original = Puntuar(id, w1, w2, pes, sig), mejor = original + (escrita == "q" ? 0 : P.UmbralTilde + Math.Max(0, Ajuste)); string? sal = null;
        foreach (int c in Variantes(w))
            if (c != id && !personal.Rechazada(w, m.Palabras[c])) { double s = Puntuar(c, w1, w2, pes, sig); if (s > mejor) { mejor = s; sal = m.Palabras[c]; } }
        return sal is null ? null : Caja(actual, sal, null);
    }

    /// <summary>Segunda oportunidad para una palabra que se dejó igual, ahora que se conoce la siguiente («hasa visto» → «has visto»).</summary>
    public string? Reconsiderar(string escrita, string actual, IReadOnlyList<string> contexto, string siguiente)
    {
        if (escrita != actual || escrita.Length < 3 || !EsAnalizable(siguiente) || !EsValida(siguiente)) return null;
        var r = Corregir(escrita, contexto, contexto.Count > 0, siguiente); return r.Motivo == Motivo.Corregida ? r.Texto : null;
    }

    IEnumerable<int> Variantes(string w)
    {
        string b = Teclado.SinTildes(w); int id = m.Id(b);
        if (id > Modelo.Inicio && (m.Marcas[id] & Marca.Espanol) != 0) yield return id;
        for (int i = 0; i < b.Length; i++)
        {
            int k = "aeiou".IndexOf(b[i]); if (k < 0) continue;
            id = m.Id(b[..i] + "áéíóú"[k] + b[(i + 1)..]);
            if (id > Modelo.Inicio && (m.Marcas[id] & Marca.Espanol) != 0 && !TildesObsoletas.Contains(m.Palabras[id])) yield return id;
        }
    }

    bool MismaBase(int a, int b) => Teclado.SinTildes(m.Palabras[a]) == Teclado.SinTildes(m.Palabras[b]);

    /// <summary>Espacio omitido: «dela» → «de la». Solo dos palabras corrientes, sin otras erratas y que suelan ir juntas.</summary>
    (string texto, double nota)? Separar(string w, int w1, int w2, double pes)
    {
        (string, double)? r = null; double mejor = double.NegativeInfinity;
        for (int i = 1; i < w.Length; i++)
        {
            int a = m.Id(w[..i]), b = m.Id(w[i..]); if (a <= Modelo.Inicio || b <= Modelo.Inicio || (m.Marcas[a] & (Marca)27) == 0 || (m.Marcas[b] & (Marca)27) == 0) continue;
            if (Math.Max(m.LogEs[a], m.LogEn[a]) < -4.5 || Math.Max(m.LogEs[b], m.LogEn[b]) < -5) continue;
            double junto = pes * m.Prob(0, Modelo.Unk, a, b) + (1 - pes) * m.Prob(1, Modelo.Unk, a, b), suelto = .12 * Math.Pow(10, Math.Max(m.LogEs[b], m.LogEn[b])); if (junto < 3 * suelto) continue;
            double s = Puntuar(a, w1, w2, pes, Modelo.Unk) + P.PesoContexto * Math.Log10(junto) - P.CosteUnion;
            if (s > mejor) { mejor = s; r = (w[..i] + " " + w[i..], s); }
        }
        return r;
    }

    double Puntuar(int c, int w1, int w2, double pes, int sig)
    {
        double p = pes * m.Prob(0, w1, w2, c) + (1 - pes) * m.Prob(1, w1, w2, c);
        if ((m.Marcas[c] & (Marca.Tecnico | Marca.Coloquial)) != 0) p = Math.Max(p, 2e-6);
        double s = P.PesoContexto * Math.Log10(p + 1e-10);
        if (sig != Modelo.Unk) s += Math.Log10(pes * m.Prob(0, w2, c, sig) + (1 - pes) * m.Prob(1, w2, c, sig) + 1e-10);
        return s;
    }

    /// <summary>Probabilidad de que la frase esté en español según las últimas palabras.</summary>
    public double ProbEspanol(IReadOnlyList<string> contexto)
    {
        if (IdiomaFijo is { } f) return f == 0 ? .98 : .02;
        double s = IdiomaInicial;
        for (int i = Math.Max(0, contexto.Count - 8); i < contexto.Count; i++)
        {
            int id = m.Id(contexto[i].ToLowerInvariant());
            if (id <= Modelo.Inicio || (m.Marcas[id] & Marca.Tecnico) != 0) continue;
            s = s * .95 + Math.Clamp(m.LogEs[id] - m.LogEn[id], -1.5, 1.5) * .6;
        }
        return Math.Clamp(1 / (1 + Math.Pow(10, -s)), .03, .97);
    }

    /// <summary>Palabra aceptada por los diccionarios (no solo frecuente).</summary>
    public bool EsValida(string w) { int id = m.Id(w.ToLowerInvariant()); return id > Modelo.Inicio && (m.Marcas[id] & (Marca)31) != 0; }

    static readonly HashSet<string> TildesObsoletas = ["sólo", "éste", "ésta", "éstos", "éstas", "ése", "ésa", "ésos", "ésas", "aquél", "aquélla", "aquéllos", "aquéllas", "guión", "dió", "fué", "vió", "tí"];

    static bool EsRisa(string w)
    {
        if (w.Length < 3) return false;
        int j = 0; foreach (char c in w) if (c is 'j' or 'h') j++;
        if (j * 3 < w.Length) return false;
        foreach (char c in w) if (c is not ('j' or 'h' or 'a' or 'e' or 'i' or 'o')) return false;
        return w.Contains("jaj") || w.Contains("jej") || w.Contains("jij") || w.Contains("hah") || w.Contains("heh") || w.Contains("jaa") || w.Contains("ajaj");
    }

    /// <summary>Conserva las mayúsculas de lo escrito; si hay forma canónica (GitHub) la usa.</summary>
    static string Caja(string original, string nueva, string? canonica)
        => canonica ?? (char.IsUpper(original[0]) && nueva.Length > 0 ? char.ToUpperInvariant(nueva[0]) + nueva[1..] : nueva);

    // ---- Búsqueda ponderada en el trie (Damerau-Levenshtein con costes de teclado) ----

    void Buscar(string w, bool valida)
    {
        _w = w; _cand.Clear(); int n = w.Length;
        _cota = n <= 2 ? 1.6f : n == 3 ? 2.1f : n <= 5 ? 3.0f : n <= 7 ? 3.6f : 4.3f;
        if (valida) _cota = Math.Min(_cota, 2.2f);
        for (int i = 0; i < n; i++)
        {
            bool dup = (i > 0 && w[i - 1] == w[i]) || (i + 1 < n && w[i + 1] == w[i]);
            bool vec = (i > 0 && Teclado.SonVecinas(w[i - 1], w[i])) || (i + 1 < n && Teclado.SonVecinas(w[i + 1], w[i]));
            _sobra[i] = dup ? P.Duplicada : vec ? P.SobraVecina : P.SobraOtra;
        }
        var f = _filas[0]; f[0] = 0; for (int i = 0; i < n; i++) f[i + 1] = f[i] + _sobra[i];
        Bajar(0, 0);
    }

    void Bajar(int nodo, int prof)
    {
        if (prof >= MaxProf) return;
        int n = _w.Length; var ant = _filas[prof]; var fila = _filas[prof + 1]; var ant2 = prof > 0 ? _filas[prof - 1] : null;
        int h = m.NodoHijo[nodo], fin = h + m.NodoNumHijos[nodo];
        for (; h < fin; h++)
        {
            char c = m.NodoLetra[h], cb = Teclado.Base(c), previa = prof > 0 ? _camino[prof - 1] : '\0';
            float falta = c == previa ? P.FaltaDoble : c == 'h' ? P.FaltaH : P.Falta;
            float min = fila[0] = ant[0] + falta;
            for (int i = 0; i < n; i++)
            {
                char t = _w[i]; float s;
                if (t == c) s = 0;
                else if (Teclado.Base(t) == cb) s = t == cb ? P.FaltaTilde : P.SobraTilde;
                else s = Teclado.SonVecinas(t, c) ? P.CambiaVecina : P.CambiaOtra;
                float v = ant[i] + s;
                float x = fila[i] + _sobra[i]; if (x < v) v = x;
                x = ant[i + 1] + falta; if (x < v) v = x;
                if (ant2 != null && i > 0 && Teclado.Base(_w[i - 1]) == cb && Teclado.Base(t) == Teclado.Base(previa) && t != _w[i - 1])
                { x = ant2[i - 1] + P.Permuta; if (x < v) v = x; }
                fila[i + 1] = v; if (v < min) min = v;
            }
            if (m.NodoPalabra[h] >= 0 && fila[n] <= _cota) _cand.Add((m.NodoPalabra[h], fila[n]));
            if (min <= _cota) { _camino[prof] = c; Bajar(h, prof + 1); }
        }
    }
}
