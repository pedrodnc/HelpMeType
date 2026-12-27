using System.Diagnostics;
using Microsoft.Win32;

namespace Corrector.App;

/// <summary>El propio ejecutable se instala y se desinstala, solo para el usuario actual y sin administrador.</summary>
static class Instalador
{
    const string ClaveApp = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Program.Nombre, Titulo = "Corrector de teclado";
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Carpeta => Path.Combine(Local, "Programs", Program.Nombre);
    static string Exe => Path.Combine(Carpeta, "Corrector.exe");
    static string Acceso => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Titulo + ".lnk");
    public static bool EstoyInstalado => string.Equals(Environment.ProcessPath, Exe, StringComparison.OrdinalIgnoreCase);

    /// <returns>true si hay que seguir ejecutando esta copia sin instalar.</returns>
    public static bool Ofrecer(bool callado)
    {
        if (!callado)
        {
            var instalar = new TaskDialogButton("Instalar"); var probar = new TaskDialogButton("Probar sin instalar");
            var r = TaskDialog.ShowDialog(new TaskDialogPage
            {
                Caption = Titulo, Heading = "¿Instalar el corrector?", Icon = TaskDialogIcon.Information, Buttons = { instalar, probar, TaskDialogButton.Cancel }, DefaultButton = instalar,
                Text = "Corrige lo que escribes en chats, notas y navegadores. Funciona sin conexión.\n\nSe instala solo para tu usuario y arranca con Windows. Puedes quitarlo desde «Aplicaciones instaladas»."
            });
            if (r == probar) return true; if (r != instalar) return false;
        }
        try { Instalar(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (!callado) MessageBox.Show("No se ha podido instalar: " + e.Message, Titulo); Environment.ExitCode = 1; return false; }
        Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = true, WorkingDirectory = Carpeta }); return false;
    }

    static void Instalar()
    {
        CerrarInstalada(); Directory.CreateDirectory(Carpeta); if (!EstoyInstalado) File.Copy(Environment.ProcessPath!, Exe, true); PrepararModelo(Carpeta);
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!; dynamic l = sh.CreateShortcut(Acceso); l.TargetPath = Exe; l.WorkingDirectory = Carpeta; l.Save();
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) k.SetValue(Program.Nombre, $"\"{Exe}\"");
        using var u = Registry.CurrentUser.CreateSubKey(ClaveApp);
        u.SetValue("DisplayName", Titulo); u.SetValue("DisplayVersion", typeof(Program).Assembly.GetName().Version!.ToString(3)); u.SetValue("DisplayIcon", Exe); u.SetValue("InstallLocation", Carpeta);
        u.SetValue("UninstallString", $"\"{Exe}\" --desinstalar"); u.SetValue("QuietUninstallString", $"\"{Exe}\" --desinstalar --silencioso"); u.SetValue("EstimatedSize", 28000); u.SetValue("NoModify", 1); u.SetValue("NoRepair", 1);
    }

    /// <summary>Conserva la configuración y el diccionario personal.</summary>
    public static void Desinstalar(bool callado)
    {
        if (!callado && MessageBox.Show("¿Desinstalar el corrector? Se conservan tu configuración y tu diccionario personal.", Titulo, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        CerrarInstalada(); Program.InicioConWindows = false; File.Delete(Acceso); Registry.CurrentUser.DeleteSubKeyTree(ClaveApp, false);
        // Un ejecutable no puede borrarse a sí mismo: lo hace cmd dos segundos después, solo con estos dos archivos.
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & del /q \"{Exe}\" \"{Path.Combine(Carpeta, "modelo.bin")}\" & rmdir \"{Carpeta}\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    static void CerrarInstalada()
    {
        foreach (var p in Process.GetProcessesByName("Corrector"))
            try { if (p.Id != Environment.ProcessId && string.Equals(p.MainModule?.FileName, Exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); } }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// <summary>El modelo va dentro del ejecutable y se extrae una vez para poder proyectarlo en memoria.</summary>
    public static string PrepararModelo(string carpeta)
    {
        string f = Path.Combine(carpeta, "modelo.bin"); using var r = typeof(Instalador).Assembly.GetManifestResourceStream("modelo.bin")!;
        if (File.Exists(f) && new FileInfo(f).Length == r.Length) return f;
        Directory.CreateDirectory(carpeta); using (var o = File.Create(f + ".tmp")) r.CopyTo(o); File.Move(f + ".tmp", f, true); return f;
    }
}
