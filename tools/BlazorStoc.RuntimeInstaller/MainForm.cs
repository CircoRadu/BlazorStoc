namespace BlazorStoc.RuntimeInstaller;

public sealed class MainForm : Form
{
    readonly Label status = new() { Dock = DockStyle.Top, Height = 54, Font = new Font("Segoe UI", 11, FontStyle.Bold), Padding = new Padding(8, 8, 8, 0) };
    readonly TextBox log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9.5f), BackColor = Color.White };
    readonly Label info = new()
    {
        Dock = DockStyle.Top, Height = 118, Padding = new Padding(10, 6, 10, 6), BackColor = Color.FromArgb(0xEE, 0xF3, 0xF8),
        Text = "Cum se foloseste:" + Environment.NewLine
            + "1. Programul trebuie pornit ca administrator si calculatorul trebuie sa aiba acces la internet (builds.dotnet.microsoft.com)." + Environment.NewLine
            + "2. Apasa \"Instaleaza / actualizeaza .NET 10\". Dupa instalare, lista de mai jos trebuie sa arate Microsoft.NETCore.App 10.0.x si Microsoft.AspNetCore.App 10.0.x." + Environment.NewLine
            + "3. Daca Windows cere repornire (cod 3010), reporneste calculatorul." + Environment.NewLine
            + "4. Runtime-ul .NET 9 ramane instalat in paralel, deci aplicatia veche merge in continuare: pasul se poate face oricand, fara oprirea aplicatiei."
    };
    readonly Button install = new() { Text = "Instaleaza / actualizeaza .NET 10", Width = 250, Height = 36 };
    readonly Button check = new() { Text = "Verifica", Width = 110, Height = 36 };
    readonly Button close = new() { Text = "Inchide", Width = 110, Height = 36 };
    readonly Progress<string> progress;

    public MainForm()
    {
        Text = "BlazorStoc - runtime .NET 10 pentru server";
        ClientSize = new Size(760, 580);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(8, 8, 8, 4) };
        buttons.Controls.AddRange([install, check, close]);
        Controls.Add(log);
        Controls.Add(buttons);
        Controls.Add(status);
        Controls.Add(info);
        progress = new Progress<string>(line => log.AppendText(line + Environment.NewLine));
        install.Click += async (_, _) => await InstallAsync();
        check.Click += (_, _) => Refresh_();
        close.Click += (_, _) => Close();
        Load += (_, _) => Refresh_();
    }

    void Refresh_()
    {
        var installed = RuntimeLogic.Installed();
        var ok = RuntimeLogic.Satisfied(installed);
        status.ForeColor = ok ? Color.FromArgb(0x1B, 0x7A, 0x3A) : Color.FromArgb(0xB0, 0x30, 0x20);
        status.Text = ok ? $".NET 10 este instalat (ASP.NET Core si .NET {RuntimeLogic.Minimum}+)." : $"Lipseste .NET 10 ({RuntimeLogic.Minimum} sau mai nou): aplicatia noua nu va porni.";
        log.Text = "Runtime-uri gasite pe acest calculator:" + Environment.NewLine + RuntimeLogic.Describe(installed) + Environment.NewLine + Environment.NewLine;
        install.Enabled = true;
    }

    async Task InstallAsync()
    {
        install.Enabled = check.Enabled = close.Enabled = false;
        try { await RuntimeLogic.RunAsync(progress, false, CancellationToken.None); }
        catch (Exception exception) { ((IProgress<string>)progress).Report("EROARE: " + exception.Message); }
        finally { var text = log.Text; Refresh_(); log.Text = text + Environment.NewLine + "--- verificare finala ---" + Environment.NewLine + RuntimeLogic.Describe(RuntimeLogic.Installed()); check.Enabled = close.Enabled = true; }
    }
}
