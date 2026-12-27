using System.Windows.Automation;
using System.Windows.Automation.Text;
using static Corrector.App.Nativo;

namespace Corrector.App;

public enum Campo { Pendiente, Seguro, Contrasena, Desconocido, FueraDePagina }

/// <summary>
/// Consulta de accesibilidad en su propio hilo (puede tardar; nunca se llama desde el gancho).
/// Responde a dos preguntas sobre el campo enfocado: ¿es de contraseña? y ¿hay una palabra pegada a la izquierda del cursor?
/// Lee como mucho UN carácter del documento.
/// </summary>
sealed class Sonda : IDisposable
{
    readonly AutoResetEvent _hay = new(false); readonly Thread _h; volatile int _epoca; volatile bool _fin, _pagina;
    /// <summary>(época, campo, borde a la izquierda o null si no se sabe, identidad del elemento enfocado)</summary>
    public Action<int, Campo, bool?, string>? AlTerminar;
    public Sonda() { _h = new(Bucle) { IsBackground = true, Name = "sonda" }; _h.SetApartmentState(ApartmentState.MTA); _h.Start(); }
    /// <param name="pagina">Exige que el foco esté dentro de un documento (navegadores).</param>
    public void Pedir(int epoca, bool pagina) { _pagina = pagina; _epoca = epoca; _hay.Set(); }
    public void Dispose() { _fin = true; _hay.Set(); }

    void Bucle()
    {
        while (true)
        {
            _hay.WaitOne(); if (_fin) return;
            int e; do { e = _epoca; Thread.Sleep(25); } while (e != _epoca); // deja que el foco y el cursor se asienten
            var (c, b, id) = Mirar(_pagina); if (e == _epoca) AlTerminar?.Invoke(e, c, b, id);
        }
    }

    /// <summary>La barra de direcciones y los menús del navegador no cuelgan de ningún Document.</summary>
    static bool EnDocumento(AutomationElement? e)
    {
        for (int i = 0; e != null && i < 80; i++) { if (e.Current.ControlType == ControlType.Document) return true; e = TreeWalker.ControlViewWalker.GetParent(e); }
        return false;
    }

    static (Campo, bool?, string) Mirar(bool pagina)
    {
        try
        {
            var hilo = GetWindowThreadProcessId(GetForegroundWindow(), out _); var g = new GUITHREADINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<GUITHREADINFO>() };
            if (GetGUIThreadInfo(hilo, ref g) && g.hwndFocus != 0)
            {
                var clase = new System.Text.StringBuilder(64); GetClassName(g.hwndFocus, clase, 64);
                if (clase.ToString().Contains("edit", StringComparison.OrdinalIgnoreCase) && (GetWindowLongPtr(g.hwndFocus, -16) & 0x20) != 0) return (Campo.Contrasena, null, "");
            }
            var el = AutomationElement.FocusedElement; if (el is null) return (Campo.Desconocido, null, "");
            string id = string.Join('.', el.GetRuntimeId());
            if (el.Current.IsPassword) return (Campo.Contrasena, null, id);
            if (pagina && !EnDocumento(el)) return (Campo.FueraDePagina, null, id);
            bool? borde = null;
            if (el.TryGetCurrentPattern(TextPattern.Pattern, out var o) && ((TextPattern)o).GetSelection() is [var sel, ..])
            {
                var r = sel.Clone(); r.MoveEndpointByRange(TextPatternRangeEndpoint.End, sel, TextPatternRangeEndpoint.Start);
                int n = r.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
                string t = r.GetText(2); borde = n == 0 || t.Length == 0 || !(char.IsLetterOrDigit(t[^1]) || "_-'@#/\\.".Contains(t[^1]));
            }
            return (Campo.Seguro, borde, id);
        }
        catch (Exception) { return (Campo.Desconocido, null, ""); } // la app de destino puede cerrarse o no implementar UIA
    }
}
