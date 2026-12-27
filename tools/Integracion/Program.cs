// Prueba real en Windows: teclea con SendInput (códigos de escaneo, solapamiento de teclas) en una ventana de verdad
// con el corrector en marcha y compara el texto final, carácter a carácter, con la simulación del espejo.
// Uso: Integracion <Corrector.exe | script.ahk> <modelo.bin> <edit|chromium> <carpeta_temporal> [--navegador ruta] [--ahk ruta] [--frases n] [--ms 8,30,80]
// SEGURIDAD: antes de cada tecla comprueba que la ventana activa es la de prueba; si no, se detiene.
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Corrector.Motor;

Console.OutputEncoding = Encoding.UTF8;
string app = args[0], tmp = Path.GetFullPath(args[3]); bool chromium = args[2] == "chromium"; bool ahk = app.EndsWith(".ahk");
string? Op(string n) { int i = Array.IndexOf(args, n); return i >= 0 ? args[i + 1] : null; }
int numFrases = int.Parse(Op("--frases") ?? "10"); int[] pausas = (Op("--ms") ?? "8,30,80").Split(',').Select(int.Parse).ToArray();
Directory.CreateDirectory(tmp); string informe = Path.Combine(tmp, "informe.txt"); File.Delete(informe);

using var modelo = new Modelo(args[1]);
string navegador = Op("--navegador") ?? ""; string objetivo = chromium ? Path.GetFileName(navegador) : "Integracion.exe";
File.WriteAllText(Path.Combine(tmp, "config.json"), JsonSerializer.Serialize(new { Aplicaciones = chromium ? [] : new[] { objetivo }, AplicacionesEstrictas = chromium ? new[] { objetivo } : [] }));
File.Delete(Path.Combine(tmp, "personal.json"));
Process? cor = null, nav = null; int fallos = 0; Form? f = null; TextBox? caja = null; string texto = ""; HttpListener? web = null;

if (chromium)
{
    int puerto = 18931; web = new(); web.Prefixes.Add($"http://127.0.0.1:{puerto}/"); web.Start(); string pagina = File.ReadAllText(Op("--pagina")!);
    new Thread(() => { try { while (true) { var c = web.GetContext(); if (c.Request.HttpMethod == "POST") { texto = new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEnd(); } else { var b = Encoding.UTF8.GetBytes(pagina); c.Response.ContentType = "text/html; charset=utf-8"; c.Response.OutputStream.Write(b); } c.Response.Close(); } } catch { } }) { IsBackground = true }.Start();
    Directory.CreateDirectory(Path.Combine(tmp, "perfil"));
    nav = Process.Start(new ProcessStartInfo(navegador, objetivo == "firefox.exe" ? $"-no-remote -profile \"{tmp}\\perfil\" http://127.0.0.1:{puerto}/" : $"--user-data-dir=\"{tmp}\\perfil\" --no-first-run --no-default-browser-check --disable-sync --window-size=1000,700 {(args.Contains("--formulario") ? "" : "--app=")}http://127.0.0.1:{puerto}/") { UseShellExecute = false })!;
    Thread.Sleep(4500);
}
else
{
    var listo = new ManualResetEventSlim();
    var h = new Thread(() => { f = new Form { Text = "Prueba de integración del corrector (no toques el teclado)", Width = 900, Height = 420, TopMost = true, StartPosition = FormStartPosition.CenterScreen }; caja = new TextBox { Multiline = true, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 12), AcceptsReturn = true }; f.Controls.Add(caja); f.Shown += (_, _) => { f.Activate(); caja.Focus(); listo.Set(); }; Application.Run(f); }) { IsBackground = true };
    h.SetApartmentState(ApartmentState.STA); h.Start(); listo.Wait();
}
cor = Process.Start(ahk ? new ProcessStartInfo(Op("--ahk")!, $"\"{app}\"") { UseShellExecute = false } : new ProcessStartInfo(app, $"--datos \"{tmp}\" --informe \"{informe}\"") { UseShellExecute = false })!;
Thread.Sleep(ahk ? 6000 : 3000);
string Leer() { if (chromium) { Thread.Sleep(450); return texto; } string r = ""; f!.Invoke(() => r = caja!.Text.Replace("\r\n", "\n")); return r; }

nint ventana = 0; string proc = "";
for (int i = 0; i < 40; i++)
{
    ventana = N.GetForegroundWindow(); N.GetWindowThreadProcessId(ventana, out uint pid); try { proc = Process.GetProcessById((int)pid).ProcessName + ".exe"; } catch { }
    if (proc.Equals(objetivo, StringComparison.OrdinalIgnoreCase)) break;
    if (proc == "ShellHost.exe" && i % 4 == 0) { N.Enviar(0x1B, false); N.Enviar(0x1B, true); Thread.Sleep(300); } // panel de configuración rápida abierto
    if (i % 4 == 1)
    {
        nint h = 0; if (f != null) f.Invoke(() => h = f.Handle); else { nav!.Refresh(); h = nav.MainWindowHandle; }
        N.Enviar(0xE8, false); N.Enviar(0xE8, true); if (h != 0) N.SetForegroundWindow(h); // tecla sin asignar: Windows solo cede el primer plano a quien generó la última entrada
    }
    if (f != null && i % 4 == 0) f.Invoke(() => { f.Activate(); caja!.Focus(); }); Thread.Sleep(500);
}
if (!ahk) for (int i = 0; i < 40 && !(File.Exists(informe) && File.ReadAllText(informe).Contains("vigilada, campo "+ "Seguro")); i++) Thread.Sleep(250);
Thread.Sleep(300);
if (!proc.Equals(objetivo, StringComparison.OrdinalIgnoreCase)) { Console.WriteLine($"ABORTADO: la ventana activa es {proc}, no {objetivo}"); Fin(3); }
nint hkl = N.GetKeyboardLayout(N.GetWindowThreadProcessId(ventana, out _)); Console.WriteLine($"objetivo={objetivo} distribución={hkl:X}");
_ = N.timeBeginPeriod(1);

if (args.Contains("--formulario"))
{
    void E(string x) { foreach (char c in x) { Tecla(c); Thread.Sleep(20); } }
    E("amifo\n"); E("holaa tecklado \n"); Thread.Sleep(300); E("hola amifo, el tecklado va bien\n"); Thread.Sleep(200);
    void Ver(string n, string e, string r) { bool ok = r == e; if (!ok) fallos++; Console.WriteLine($"{(ok ? "OK   " : "FALLO")} {n}: «{r.Replace("\n", "⏎")}»"); }
    var v = JsonSerializer.Deserialize<string[]>(Leer())!; Ver("usuario intacto", "amifo", v[0]); Ver("contraseña intacta tras cambio de foco automático", "holaa tecklado ", v[1]); Ver("área de texto corregida", "hola amigo, el teclado va bien\n", v[2]);
    N.Enviar(0xA2, false); Pulsar('L'); N.Enviar(0xA2, true); Thread.Sleep(400); long antes = Palabras(); E("amifo tecklado "); Thread.Sleep(900); long d = Palabras() - antes; if (d != 0) fallos++;
    Console.WriteLine($"{(d == 0 ? "OK   " : "FALLO")} barra de direcciones: {d} palabras analizadas"); Fin(fallos == 0 ? 0 : 1);
}
long Palabras() => long.Parse(File.ReadAllLines(informe).First(l => l.StartsWith("Palabras terminadas")).Split(':')[1]);
// ---- Frases con erratas (generadas) + casos especiales ----
var frases = File.ReadLines(Op("--datos-prueba")!).Select(l => JsonDocument.Parse(l).RootElement).Where(e => e.GetProperty("conjunto").GetString() is "es_erratas" or "tec_erratas").Select(e => string.Join(' ', e.GetProperty("entrada").EnumerateArray().Select(x => x.GetString()))).Where((_, i) => i % 97 == 0).Take(numFrases).ToList();
frases.Insert(0, "hols amifo eestamos lkistos para hganar, comno siempre.");
frases.Insert(1, "teclado hola q pasa quiewero pasar a limpieo trodsoas los proyectos de ghithub");
foreach (int ms in pausas)
{
    int car = 0, malas = 0, corr = 0, perdidas = 0; var r = new Random(ms); var sw = Stopwatch.StartNew(); int palabras = 0;
    foreach (var fr in frases)
    {
        string antes = Leer(); foreach (char c in fr) { Tecla(c); Pausa(ms, r); }
        Tecla('\n'); Thread.Sleep(ahk ? 400 : 120); string real = Leer(); string escrito = real.StartsWith(antes) ? real[antes.Length..] : "<<TEXTO ANTERIOR ALTERADO>>" + real;
        string esperado = Simular(fr + "\n"); car += fr.Length + 1; palabras += fr.Split(' ').Length;
        if (ahk) { var a = escrito.TrimEnd('\n').Split(' '); var b = fr.Split(' '); var e = esperado.TrimEnd('\n').Split(' '); if (a.Length != b.Length) malas++; else for (int i = 0; i < a.Length; i++) { if (e[i] != b[i]) { corr++; if (a[i] == b[i]) perdidas++; } } if (malas > 0 || ms <= 30) Console.WriteLine($"   {fr}\n     -> {escrito.TrimEnd()}"); }
        else if (escrito != esperado) { malas++; fallos++; Console.WriteLine($"  DIFERENCIA a {ms} ms\n    tecleado: {fr}\n    esperado: {esperado.TrimEnd()}\n    real:     {escrito.TrimEnd()}"); }
        else { var b = fr.Split(' '); var e = esperado.TrimEnd('\n').Split(' '); for (int i = 0; i < b.Length; i++) if (b[i] != e[i]) corr++; }
    }
    Console.WriteLine($"pausa {ms,3} ms: {frases.Count} frases, {palabras} palabras, {car} pulsaciones ({car / sw.Elapsed.TotalSeconds:F0}/s), correcciones={corr}, " + (ahk ? $"no aplicadas={perdidas}, frases con texto alterado={malas}" : $"frases distintas a lo esperado={malas}"));
}

if (!ahk)
{
    // ---- Casos especiales ----
    void Caso(string nombre, string esperado, Action a) { string antes = Leer(); a(); Thread.Sleep(150); string s = Leer(); s = s.StartsWith(antes) ? s[antes.Length..] : "<<ALTERADO>>"; bool ok = s == esperado; if (!ok) fallos++; Console.WriteLine($"{(ok ? "OK   " : "FALLO")} {nombre}: «{s.Replace("\n", "⏎")}»{(ok ? "" : $" (esperado «{esperado.Replace("\n", "⏎")}»)")}"); Tecla('\n'); Thread.Sleep(60); }
    void T(string s) { foreach (char c in s) { Tecla(c); Thread.Sleep(12); } }
    Caso("deshacer con Ctrl+Retroceso", "mi tecklado ", () => { T("mi tecklado "); Thread.Sleep(60); Acorde(0x11, 8); });
    Caso("seguir tras deshacer", "mi tecklado amigo ", () => { T("mi tecklado amifo "); });
    Caso("retroceso dentro de palabra", "programación ", () => T("programaz\bcion "));
    Caso("tilde con tecla muerta", "canción amigo café ", () => T("canción amifo caffé "));
    Caso("apóstrofo inyectado (remapeado por AutoHotkey)", "don't stop ", () => { T("don"); N.Unicode('\''); T("t stop "); });
    Caso("mayúscula inicial", "También ", () => T("Tambien "));
    Caso("flecha a mitad de palabra: no corrige el fragmento", "programacion", () => { T("progracion"); for (int i = 0; i < 4; i++) { Pulsar(0x25); Thread.Sleep(20); } Thread.Sleep(200); T("ma"); Thread.Sleep(50); Pulsar(0x23); Thread.Sleep(200); });
    Caso("identificadores", "getUserById user_id amifo.txt ", () => T("getUserById user_id amifo.txt "));
}
Thread.Sleep(1200); if (File.Exists(informe)) Console.WriteLine("--- informe del corrector ---\n" + File.ReadAllText(informe));
var est = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(app))!, "stats.txt"); if (ahk && File.Exists(est)) Console.WriteLine("contadores 2.1: " + File.ReadAllText(est).Replace("\n", " "));
Fin(fallos == 0 ? 0 : 1);

string Simular(string s)
{
    var p = new Personal(); var e = new Espejo(new MotorCorreccion(modelo, p), p); e.Reiniciar(true); var t = new StringBuilder();
    foreach (char c in s) if (c is ' ' or '\n') { if (e.Terminar() is { } x) { t.Length -= x.Borrar; t.Append(x.Escribir); } e.Separador(c); t.Append(c); } else { e.Escribir(c); t.Append(c); }
    return t.ToString();
}
void Pausa(int ms, Random r) { if (ms > 0) Thread.Sleep(Math.Max(1, (int)(ms * (.5 + r.NextDouble())))); }
void Guardia() { if (N.GetForegroundWindow() != ventana) { Console.WriteLine("ABORTADO: la ventana de prueba perdió el foco; no se teclea en otras ventanas."); Fin(3); } }
void Tecla(char c)
{
    Guardia(); if (c == '\b') { Pulsar(8); return; } if (c == '\n') { Pulsar(13); return; }
    int i = "áéíóúÁÉÍÓÚ".IndexOf(c); if (i >= 0) { Pulsar(N.VkKeyScanEx('´', hkl) & 0xFF); c = "aeiouAEIOU"[i]; }
    short v = N.VkKeyScanEx(c, hkl); if (v == -1) throw new Exception($"sin tecla para {c}"); bool may = (v & 0x100) != 0, altgr = (v & 0x600) == 0x600;
    if (may) N.Enviar(0xA0, false); if (altgr) { N.Enviar(0xA2, false); N.Enviar(0xA5, false); } Pulsar(v & 0xFF); if (altgr) { N.Enviar(0xA5, true); N.Enviar(0xA2, true); } if (may) N.Enviar(0xA0, true);
}
void Pulsar(int vk) { Guardia(); N.Enviar(vk, false); N.Enviar(vk, true); }
void Acorde(int m, int vk) { Guardia(); N.Enviar(m == 0x11 ? 0xA2 : m, false); Pulsar(vk); N.Enviar(m == 0x11 ? 0xA2 : m, true); }
void Fin(int c)
{
    try { if (cor is { HasExited: false }) cor.Kill(true); } catch { } try { if (nav is { HasExited: false }) nav.Kill(true); } catch { }
    Environment.Exit(c);
}

static unsafe class N
{
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public ushort vk; [FieldOffset(10)] public ushort sc; [FieldOffset(12)] public uint fl; }
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT* p, int s);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint c, uint t);
    [DllImport("user32.dll", EntryPoint = "VkKeyScanExW", CharSet = CharSet.Unicode)] public static extern short VkKeyScanEx(char c, nint hkl);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] public static extern nint GetKeyboardLayout(uint t);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    public static void Enviar(int vk, bool arriba) { bool ext = vk is (>= 0x21 and <= 0x2E) or 0xA3 or 0xA5; var i = new INPUT { type = 1, vk = (ushort)vk, sc = (ushort)MapVirtualKeyW((uint)vk, 0), fl = (arriba ? 2u : 0) | (ext ? 1u : 0) }; SendInput(1, &i, sizeof(INPUT)); }
    public static void Unicode(char c) { var i = new INPUT { type = 1, sc = c, fl = 4 }; SendInput(1, &i, sizeof(INPUT)); i.fl = 6; SendInput(1, &i, sizeof(INPUT)); }
}
