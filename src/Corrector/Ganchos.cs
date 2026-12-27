using System.Diagnostics;
using System.Runtime.InteropServices;
using Corrector.Motor;
using static Corrector.App.Nativo;

namespace Corrector.App;

/// <summary>
/// Captura e inyección. Todo ocurre en un único hilo.
///
/// Sin condiciones de carrera por construcción: Windows no entrega la siguiente pulsación hasta que el gancho
/// de bajo nivel devuelve el control. Al llegar un espacio o Intro se corrige y se inyecta la edición ANTES de
/// dejar pasar el separador; las teclas que el usuario pulse mientras tanto quedan en cola detrás.
///
/// Los ganchos solo están instalados mientras la ventana activa es una aplicación autorizada.
/// </summary>
sealed unsafe class Ganchos : IDisposable
{
    static readonly nuint Firma = 0x43503330; // marca de nuestras propias inyecciones
    readonly Configuracion _cfg; readonly MotorCorreccion _motor; readonly Espejo _espejo; readonly Sonda _sonda = new();
    public readonly Estadisticas Est = new();
    readonly Thread _hilo; uint _idHilo; readonly HookProc _pt, _pr; readonly WinEventProc _pe, _pf; readonly ManualResetEventSlim _listo = new();
    nint _ht, _hr; nint _ventana; bool _estricta; int _epoca; Campo _campo = Campo.Desconocido; char _muerta; nint _hkl; bool _esperaApostrofo, _soloCampo; string _idCampo = ""; bool _mayus; long _ultimoEvento;
    readonly System.Collections.Concurrent.ConcurrentQueue<Action> _cola = new();
    public string Aplicacion { get; private set; } = "";
    public bool Instalado => _ht != 0;
    public Campo EstadoCampo => _campo;

    public Ganchos(Configuracion cfg, MotorCorreccion motor, Personal personal)
    {
        _cfg = cfg; _motor = motor; _espejo = new(motor, personal) { AlSuceder = Anotar }; _pt = Tecla; _pr = Raton; _pe = (_, _, h, _, _, _, _) => CambioVentana(GetForegroundWindow());
        _pf = (_, _, h, _, _, _, _) =>
        {
            // La página puede mover el foco sola (usuario -> contraseña): se vuelve a comprobar el campo.
            if (_ht != 0 && _estricta) ComprobarCampo();
        };
        _sonda.AlTerminar = (e, c, b, id) => EnHilo(() =>
        {
            if (e != _epoca) return; Est.Sondas++; _campo = c; if (c == Campo.Contrasena) { Est.Contrasenas++; _espejo.Reiniciar(false); return; }
            bool otro = id != _idCampo; _idCampo = id;
            if (c == Campo.FueraDePagina || (_soloCampo && otro)) _espejo.Reiniciar(false);
            if (_soloCampo && !otro) return;
            if (b is { } borde) _espejo.ConfirmarBorde(borde); else Est.SondasSinRespuesta++;
        });
        _hilo = new(Bucle) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "ganchos" }; _hilo.Start(); _listo.Wait();
    }

    /// <summary>Ejecuta una acción en el hilo de captura (cambios de configuración, resultados de la sonda).</summary>
    public void EnHilo(Action a) { _cola.Enqueue(a); PostThreadMessage(_idHilo, WM_APP, 0, 0); }
    public void AplicarConfiguracion() => EnHilo(() => { _espejo.AprenderManuales = _cfg.AprenderCorreccionesManuales; _motor.Nivel = _cfg.Nivel; _motor.IdiomaFijo = _cfg.Idioma switch { "es" => 0, "en" => 1, _ => null }; _ventana = 0; CambioVentana(GetForegroundWindow()); });

    void Bucle()
    {
        _idHilo = GetCurrentThreadId();
        for (int i = 0; i < 400; i++) _motor.Corregir(i % 2 == 0 ? "programacionn" : "holaa", ["mi"]); // compila el camino caliente antes de instalar nada
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        SetWinEventHook(3 /*EVENT_SYSTEM_FOREGROUND*/, 3, 0, _pe, 0, 0, 0); SetWinEventHook(0x8005 /*EVENT_OBJECT_FOCUS*/, 0x8005, 0, _pf, 0, 0, 0); SetTimer(0, 0, 3000, 0);
        _listo.Set(); AplicarConfiguracion();
        while (GetMessage(out var m, 0, 0, 0) > 0)
        {
            while (_cola.TryDequeue(out var a)) a();
            if (m.message == WM_TIMER) Vigilar();
            DispatchMessage(m);
        }
        Quitar();
    }

    void CambioVentana(nint h)
    {
        if (h == _ventana && h != 0) return; _ventana = h; Aplicacion = ProcesoDe(h);
        _estricta = _cfg.AplicacionesEstrictas.Contains(Aplicacion, StringComparer.OrdinalIgnoreCase);
        bool permitida = _cfg.Activo && (_estricta || _cfg.Aplicaciones.Contains(Aplicacion, StringComparer.OrdinalIgnoreCase));
        if (permitida) { Poner(); PosicionDesconocida(); } else { Quitar(); _espejo.Reiniciar(false); }
    }

    void Poner()
    {
        if (_ht != 0) return; _mayus = (GetKeyState(VK_CAPITAL) & 1) != 0; nint mod = GetModuleHandle(null);
        _ht = SetWindowsHookEx(WH_KEYBOARD_LL, _pt, mod, 0); _hr = SetWindowsHookEx(WH_MOUSE_LL, _pr, mod, 0); _ultimoEvento = Environment.TickCount64;
    }
    void Quitar() { if (_ht != 0) UnhookWindowsHookEx(_ht); if (_hr != 0) UnhookWindowsHookEx(_hr); _ht = _hr = 0; }

    /// <summary>Windows retira sin avisar los ganchos que alguna vez tardan demasiado: si hay entrada que no vemos, se reinstalan.</summary>
    void Vigilar()
    {
        if (GetForegroundWindow() != _ventana) CambioVentana(GetForegroundWindow());
        if (_ht == 0) return; var i = new LASTINPUTINFO { cbSize = 8 }; GetLastInputInfo(ref i);
        long haceSistema = (uint)(Environment.TickCount - (int)i.dwTime), haceNuestro = Environment.TickCount64 - _ultimoEvento;
        if (haceSistema < 1000 && haceNuestro > 2500) { Quitar(); Poner(); PosicionDesconocida(); Est.GanchosReinstalados++; }
    }

    void PosicionDesconocida(bool cambiaCampo = true)
    {
        _espejo.Reiniciar(false); _muerta = '\0'; _epoca++; if (cambiaCampo) _campo = Campo.Pendiente; _soloCampo = false; _sonda.Pedir(_epoca, _estricta);
    }

    /// <summary>Vuelve a mirar qué campo tiene el foco sin olvidar lo tecleado. En navegadores no se corrige hasta que responde.</summary>
    void ComprobarCampo()
    {
        if (_campo == Campo.Pendiente && !_soloCampo) { _sonda.Pedir(++_epoca, _estricta); return; }
        if (_estricta) _campo = Campo.Pendiente; _soloCampo = true; _sonda.Pedir(++_epoca, _estricta);
    }

    nint Raton(int code, nint w, nint l)
    {
        if (code >= 0) { _ultimoEvento = Environment.TickCount64; if (w is 0x201 or 0x204 or 0x207 or 0x20B) PosicionDesconocida(); }
        return CallNextHookEx(_hr, code, w, l);
    }

    nint Tecla(int code, nint w, nint l)
    {
        if (code < 0) return CallNextHookEx(_ht, code, w, l);
        var k = (KBDLLHOOKSTRUCT*)l; _ultimoEvento = Environment.TickCount64;
        if (k->dwExtraInfo == Firma || (w != WM_KEYDOWN && w != WM_SYSKEYDOWN)) return CallNextHookEx(_ht, code, w, l);
        bool tragar = false; long t = Stopwatch.GetTimestamp();
        try { tragar = Procesar((int)k->vkCode, k->scanCode); }
        catch (Exception e) { _espejo.Reiniciar(false); Registro.Error(e); }
        if (k->vkCode is VK_SPACE or VK_RETURN) Est.Latencia(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        return tragar ? 1 : CallNextHookEx(_ht, code, w, l);
    }

    bool Permitido => _campo == Campo.Seguro || (!_estricta && _campo != Campo.Contrasena);

    /// <returns>true si la pulsación no debe llegar a la aplicación.</returns>
    bool Procesar(int vk, uint sc)
    {
        if (vk == VK_CAPITAL) { _mayus = !_mayus; return false; }
        if (vk is VK_SHIFT or VK_CONTROL or VK_MENU or >= VK_LSHIFT and <= VK_RMENU or 0x90 or 0x91) return false;
        Est.Teclas++;
        if (_campo is Campo.Contrasena or Campo.FueraDePagina) { if (vk is VK_TAB or VK_RETURN) PosicionDesconocida(); return false; } // en contraseñas no se guarda nada

        // Algunos remapeadores (AutoHotkey) convierten Menú o Ctrl derecho+Intro en un apóstrofo inyectado: se espera a que llegue.
        if (_esperaApostrofo) { _esperaApostrofo = false; if (vk != VK_PACKET) PosicionDesconocida(false); }
        if (vk == VK_PACKET) { Caracter((char)sc); return false; }

        bool ctrl = Pulsada(VK_CONTROL), alt = Pulsada(VK_MENU), altgr = Pulsada(VK_RMENU), win = Pulsada(VK_LWIN) || Pulsada(VK_RWIN);
        if (vk == VK_APPS || (vk == VK_RETURN && Pulsada(VK_RCONTROL))) { _esperaApostrofo = true; return false; }
        if (win || vk is VK_LWIN or VK_RWIN) return false; // atajos del sistema: el cambio de ventana llega por su propio evento
        if ((ctrl || alt) && !altgr)
        {
            if (ctrl && !alt && vk == VK_BACK && _espejo.PuedeDeshacer && _espejo.Deshacer() is { } u) { Inyectar(u, true); return true; }
            if (ctrl && vk == 'C') return false;
            PosicionDesconocida(false); return false;
        }
        switch (vk)
        {
            case VK_BACK: _muerta = '\0'; _espejo.Retroceso(); return false;
            case VK_SPACE when _muerta == '\0': Terminar(' '); return false;
            case VK_RETURN: // En un navegador, Intro tras una sola palabra suele ser un formulario (usuario, búsqueda): no se toca.
                if (_cfg.CorregirAlPulsarIntro && !(_estricta && !_espejo.Texto.Contains(' '))) Terminar('\n'); else _espejo.Reiniciar(true);
                if (_estricta) ComprobarCampo(); return false;
            case VK_ESCAPE or >= 0x21 and <= 0x2E: PosicionDesconocida(false); return false; // Esc, navegación, Insertar, Supr
            case VK_TAB: PosicionDesconocida(); return false;
            case >= 0x70 and <= 0x87: if (vk <= 0x7B) PosicionDesconocida(false); return false; // F1–F12; F13–F24 suelen ser macros
            case >= 0xA6 and <= 0xB7: return false; // multimedia
        }
        Traducir(vk, sc, altgr); return false;
    }

    void Terminar(char sep)
    {
        if (!Permitido) { _espejo.Reiniciar(true); return; } // tras un separador la posición vuelve a ser conocida
        var ed = _espejo.Terminar(); if (ed is { } e && !Inyectar(e, false)) { _espejo.Reiniciar(false); return; }
        _espejo.Separador(sep);
    }

    void Caracter(char c)
    {
        if (char.IsControl(c)) return;
        if (c == ' ') Terminar(' '); else _espejo.Escribir(c);
    }

    void Traducir(int vk, uint sc, bool altgr)
    {
        byte* e = stackalloc byte[256]; new Span<byte>(e, 256).Clear(); char* b = stackalloc char[8];
        if (Pulsada(VK_SHIFT)) e[VK_SHIFT] = 0x80; if (_mayus) e[VK_CAPITAL] = 1; if (altgr) { e[VK_CONTROL] = 0x80; e[VK_MENU] = 0x80; }
        var hilo = GetWindowThreadProcessId(_ventana, out _);
        nint hkl = GetKeyboardLayout(hilo); if (hkl != _hkl) { _hkl = hkl; Teclado.Establecer(Distribucion.Filas(hkl)); }
        int n = ToUnicodeEx((uint)vk, sc, e, b, 8, 4 /* no altera el estado de teclas muertas */, _hkl);
        if (n < 0) { if (_muerta != '\0') { _espejo.Escribir(_muerta); _espejo.Escribir(b[0]); _muerta = '\0'; } else _muerta = b[0]; return; }
        if (n == 0) return;
        if (_muerta != '\0')
        {
            char m = _muerta; _muerta = '\0'; char c = b[0] > 127 && char.IsLetter(b[0]) && Teclado.Base(b[0]) != b[0] ? b[0] : Componer(m, b[0]); // según la app, Windows ya la entrega compuesta
            if (c != '\0') _espejo.Escribir(c); else { _espejo.Escribir(m); if (b[0] == ' ') return; Caracter(b[0]); }
            return;
        }
        for (int i = 0; i < n; i++) Caracter(b[i]);
    }

    static char Componer(char muerta, char c)
    {
        int i = "aeiouAEIOU".IndexOf(c); if (i < 0) return muerta == '~' && c is 'n' or 'N' ? (c == 'n' ? 'ñ' : 'Ñ') : '\0';
        return muerta switch { '´' or '\'' => "áéíóúÁÉÍÓÚ"[i], '`' => "àèìòùÀÈÌÒÙ"[i], '¨' or '"' => "äëïöüÄËÏÖÜ"[i], '^' => "âêîôûÂÊÎÔÛ"[i], _ => '\0' };
    }

    bool Inyectar(Edicion ed, bool soltarCtrl)
    {
        var v = new List<INPUT>(2 * (ed.Borrar + ed.Escribir.Length) + 4);
        void T(int vk, uint f, ushort sc = 0) => v.Add(new() { type = 1, ki = new() { wVk = (ushort)vk, wScan = sc, dwFlags = f, dwExtraInfo = Firma } });
        // Con Ctrl pulsado, Retroceso borraría palabras enteras: se suelta y se restaura.
        bool ci = soltarCtrl && Pulsada(VK_LCONTROL), cd = soltarCtrl && Pulsada(VK_RCONTROL);
        if (ci) T(VK_LCONTROL, KEYEVENTF_KEYUP, 0x1D); if (cd) T(VK_RCONTROL, KEYEVENTF_KEYUP | KEYEVENTF_EXTENDEDKEY, 0x1D);
        for (int i = 0; i < ed.Borrar; i++) { T(VK_BACK, 0, 0x0E); T(VK_BACK, KEYEVENTF_KEYUP, 0x0E); }
        foreach (char c in ed.Escribir) { T(0, KEYEVENTF_UNICODE, c); T(0, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP, c); }
        if (ci) T(VK_LCONTROL, 0, 0x1D); if (cd) T(VK_RCONTROL, KEYEVENTF_EXTENDEDKEY, 0x1D);
        fixed (INPUT* p = CollectionsMarshal.AsSpan(v))
            if (v.Count > 0 && SendInput((uint)v.Count, p, sizeof(INPUT)) != v.Count) { Est.InyeccionesFallidas++; return false; }
        return true;
    }

    void Anotar(Suceso s, string a, string b)
    {
        Est.Sucesos[(int)s]++;
        if (_cfg.DiagnosticoConPalabras && a.Length > 0) Registro.Palabra($"{s}\t{a}\t{b}");
    }

    public void Dispose() { PostThreadMessage(_idHilo, WM_QUIT, 0, 0); _hilo.Join(2000); _sonda.Dispose(); }
}
