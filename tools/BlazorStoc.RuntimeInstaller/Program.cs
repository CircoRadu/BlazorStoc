using System.Diagnostics;
using System.Security.Principal;

namespace BlazorStoc.RuntimeInstaller;

static class Program
{
    // Fara argumente: fereastra (cere drepturi de administrator). --list: arata ce ar descarca (fara descarcare); --check: afiseaza ce exista (cod 0 = .NET 10 complet, 1 = lipseste). --download-only: descarca si verifica, fara instalare.
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--check"))
        {
            var installed = RuntimeLogic.Installed();
            Console.Out.WriteLine(RuntimeLogic.Describe(installed));
            return RuntimeLogic.Satisfied(installed) ? 0 : 1;
        }
        if (args.Contains("--list"))
        {
            using var http = new HttpClient();
            foreach (var file in RuntimeLogic.FindLatestAsync(http, CancellationToken.None).GetAwaiter().GetResult()) Console.Out.WriteLine($"{file.Name} {file.Version} {file.Url} sha512={file.Sha512[..16]}...");
            return 0;
        }
        if (args.Contains("--download-only"))
        {
            var ok = RuntimeLogic.RunAsync(new Progress<string>(Console.Out.WriteLine), true, CancellationToken.None).GetAwaiter().GetResult();
            return ok ? 0 : 1;
        }
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" }); }
            catch (System.ComponentModel.Win32Exception) { MessageBox.Show("Instalarea runtime-ului cere drepturi de administrator.", "BlazorStoc .NET 10", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            return 0;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
