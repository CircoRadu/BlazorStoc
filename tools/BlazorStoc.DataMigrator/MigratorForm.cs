using System.Diagnostics;
using System.Text;

namespace BlazorStoc.DataMigrator;

/// <summary>Moves the RO-eFactura files between two installations: Export (development PC) writes one ZIP, Import (server) reads it. Import is simulated first (nothing changes), then done. The ANAF sign-in never travels.</summary>
public sealed class MigratorForm : Form
{
    private readonly RadioButton export = new() { Text = "Export (pe PC-ul de dezvoltare)", AutoSize = true, Checked = true }, import = new() { Text = "Import (pe server)", AutoSize = true };
    private readonly TextBox dataRoot = new() { Width = 560 }, package = new() { Width = 560 };
    private readonly Button browseRoot = new() { Text = "Alege…", AutoSize = true }, browsePackage = new() { Text = "Alege…", AutoSize = true };
    private readonly ComboBox found = new() { Width = 560, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox replace = new() { Text = "La import, înlocuiește și fișierele arhivă existente pe server (cele vechi se salvează întâi)", AutoSize = true };
    private readonly Button run = new() { Text = "Exportă", AutoSize = true }, simulate = new() { Text = "1. Simulează importul", AutoSize = true, Visible = false }, doImport = new() { Text = "2. Importă", AutoSize = true, Visible = false, Enabled = false };
    private readonly Label summary = new() { AutoSize = true, MaximumSize = new Size(780, 0) };
    private readonly TextBox log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9f), BackColor = Color.White };
    private readonly string script;
    private readonly string? embeddedPackage;
    private bool busy;

    public MigratorForm()
    {
        Text = "Migrare facturi RO-eFactura · BlazorStoc";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(820, 640);
        MinimumSize = new Size(760, 560);
        Font = new Font("Segoe UI", 9.5f);
        script = ExtractScript();
        embeddedPackage = ExtractEmbeddedPackage();

        var intro = new Label { Text = "Mută facturile descărcate de la ANAF (ZIP-uri), arhiva listelor, ultima listare și numărătorile de descărcări. Autentificarea ANAF nu se mută: o faci pe server.", Location = new Point(14, 10), Size = new Size(790, 40) };
        export.Location = new Point(14, 56); import.Location = new Point(300, 56);
        var rootLabel = new Label { Text = "Folderul de date al aplicației (cel care conține subfolderul „data”):", AutoSize = true, Location = new Point(14, 90) };
        found.Location = new Point(14, 112); dataRoot.Location = new Point(14, 142); browseRoot.Location = new Point(582, 140);
        var packageLabel = new Label { Text = "Fișierul pachet (ZIP):", AutoSize = true, Location = new Point(14, 178) };
        package.Location = new Point(14, 200); browsePackage.Location = new Point(582, 198);
        replace.Location = new Point(14, 236); replace.Visible = false;
        run.Location = new Point(14, 268); simulate.Location = new Point(14, 268); doImport.Location = new Point(210, 268);
        summary.Location = new Point(14, 308);
        log.Location = new Point(14, 346); log.Size = new Size(792, 280); log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        Controls.AddRange([intro, export, import, rootLabel, found, dataRoot, browseRoot, packageLabel, package, browsePackage, replace, run, simulate, doImport, summary, log]);

        foreach (var candidate in Candidates()) found.Items.Add(candidate);
        found.Items.Insert(0, "(alege un folder găsit pe acest calculator sau scrie unul mai jos)");
        found.SelectedIndex = found.Items.Count > 1 ? 1 : 0;
        found.SelectedIndexChanged += (_, _) => { if (found.SelectedIndex > 0) dataRoot.Text = found.SelectedItem!.ToString()!.Split('|')[0].Trim(); };
        if (found.SelectedIndex > 0) dataRoot.Text = found.SelectedItem!.ToString()!.Split('|')[0].Trim();
        package.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "efactura-migrare-" + DateTime.Now.ToString("yyyyMMdd") + ".zip");
        export.CheckedChanged += (_, _) => ModeChanged();
        if (embeddedPackage is not null) { import.Checked = true; ModeChanged(); }   // the file carries a package: it is made for the server, so the window opens on Import
        browseRoot.Click += (_, _) => { using var dialog = new FolderBrowserDialog { Description = "Folderul de date al aplicației (conține subfolderul data)" }; if (dialog.ShowDialog(this) == DialogResult.OK) dataRoot.Text = dialog.SelectedPath; };
        browsePackage.Click += (_, _) =>
        {
            if (export.Checked) { using var save = new SaveFileDialog { FileName = Path.GetFileName(package.Text), Filter = "Pachet (*.zip)|*.zip" }; if (save.ShowDialog(this) == DialogResult.OK) package.Text = save.FileName; }
            else { using var open = new OpenFileDialog { Filter = "Pachet (*.zip)|*.zip" }; if (open.ShowDialog(this) == DialogResult.OK) package.Text = open.FileName; }
        };
        dataRoot.TextChanged += (_, _) => { ShowSummary(); doImport.Enabled = false; };
        package.TextChanged += (_, _) => doImport.Enabled = false;
        replace.CheckedChanged += (_, _) => doImport.Enabled = false;
        run.Click += async (_, _) => await RunAsync("Export", ["-Export", "-DataRoot", dataRoot.Text.Trim(), "-Package", package.Text.Trim()]);
        simulate.Click += async (_, _) => doImport.Enabled = await RunAsync("Simulare import (nu schimbă nimic)", ImportArguments(whatIf: true));
        doImport.Click += async (_, _) =>
        {
            if (MessageBox.Show("Se copiază facturile și fișierele arhivă în folderul de date al aplicației. Ce există deja nu se suprascrie" + (replace.Checked ? ", cu excepția fișierelor arhivă, care se înlocuiesc după ce se salvează cele vechi" : "") + ". Aplicația nu trebuie să aibă o preluare în curs. Continui?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            await RunAsync("Import", ImportArguments(whatIf: false));
            doImport.Enabled = false;
        };
        FormClosing += (_, args) => { if (busy) args.Cancel = true; else { try { File.Delete(script); if (embeddedPackage is not null) File.Delete(embeddedPackage); } catch (IOException) { } } };
        ShowSummary();
    }

    private void ModeChanged()
    {
        var exporting = export.Checked;
        run.Visible = exporting; simulate.Visible = !exporting; doImport.Visible = !exporting; replace.Visible = !exporting;
        doImport.Enabled = false;
        package.Text = exporting ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "efactura-migrare-" + DateTime.Now.ToString("yyyyMMdd") + ".zip") : embeddedPackage ?? "";
        ShowSummary();
    }

    private string[] ImportArguments(bool whatIf)
    {
        var arguments = new List<string> { "-Import", "-DataRoot", dataRoot.Text.Trim(), "-Package", package.Text.Trim() };
        if (replace.Checked) arguments.Add("-ReplaceState");
        if (whatIf) arguments.Add("-WhatIf");
        return [.. arguments];
    }

    /// <summary>Folders on this PC that look like a data root of the application (they have data\efactura-zips or data\anaf-configuration.json), with what they hold.</summary>
    private static IEnumerable<string> Candidates()
    {
        var roots = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BlazorStoc"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BlazorStoc-MariaDB") };
        foreach (var root in roots.Where(Directory.Exists)) yield return root + " | " + Describe(root);
    }

    private static string Describe(string root)
    {
        var zips = Path.Combine(root, "data", "efactura-zips");
        var count = Directory.Exists(zips) ? Directory.GetFiles(zips, "*.zip").Length : 0;
        var files = new[] { "efactura-archive.json", "efactura-last.json", "efactura-state.json" }.Where(name => File.Exists(Path.Combine(root, "data", name))).ToList();
        return count + " facturi ZIP" + (files.Count > 0 ? ", " + string.Join(", ", files) : ", fără fișiere arhivă");
    }

    private void ShowSummary()
    {
        var root = dataRoot.Text.Trim();
        var included = embeddedPackage is null ? "" : "Pachetul inclus în program: facturile descărcate de pe dezvoltare. ";
        summary.Text = included + (root.Length == 0 ? "" : Directory.Exists(Path.Combine(root, "data")) ? "În folderul ales: " + Describe(root) + "." : "În folderul ales nu există subfolderul „data”.");
    }

    private string ExtractScript()
    {
        using var stream = typeof(MigratorForm).Assembly.GetManifestResourceStream("migrate-efactura-data.ps1") ?? throw new InvalidOperationException("Scriptul de migrare lipsește din program.");
        var path = Path.Combine(Path.GetTempPath(), "BlazorStocMigrare-" + Guid.NewGuid().ToString("N") + ".ps1");
        using (var file = File.Create(path)) stream.CopyTo(file);
        return path;
    }

    /// <summary>The package carried inside the file (made by -Export, real invoices), copied to %TEMP% for the import and deleted when the window closes; null when the file carries none.</summary>
    private static string? ExtractEmbeddedPackage()
    {
        using var stream = typeof(MigratorForm).Assembly.GetManifestResourceStream("efactura-migrare.zip");
        if (stream is null) return null;
        var path = Path.Combine(Path.GetTempPath(), "BlazorStocMigrare-" + Guid.NewGuid().ToString("N") + ".zip");
        using (var file = File.Create(path)) stream.CopyTo(file);
        return path;
    }

    private async Task<bool> RunAsync(string title, string[] arguments)
    {
        if (dataRoot.Text.Trim().Length == 0 || package.Text.Trim().Length == 0) { MessageBox.Show("Alege folderul de date și fișierul pachet.", Text); return false; }
        busy = true; UseWaitCursor = true; run.Enabled = simulate.Enabled = doImport.Enabled = false;
        Append(Environment.NewLine + "──── " + title + " · " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + " ────");
        var problem = false;
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (var part in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script }) start.ArgumentList.Add(part);
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            void Handle(string? line) { if (line is null) return; if (line.Contains("WARNING") || line.Contains("Damaged") || line.Contains("not found", StringComparison.OrdinalIgnoreCase)) problem = true; BeginInvoke(() => Append(line)); }
            process.OutputDataReceived += (_, e) => Handle(e.Data);
            process.ErrorDataReceived += (_, e) => { if (e.Data is not null) problem = true; Handle(e.Data); };
            process.BeginOutputReadLine(); process.BeginErrorReadLine();
            await process.WaitForExitAsync();
            var ok = process.ExitCode == 0 && !problem;
            Append(ok ? "──── terminat fără probleme ────" : "──── terminat cu probleme (cod " + process.ExitCode + ") — citește mesajele de mai sus ────");
            return ok;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { Append("Nu s-a putut porni PowerShell: " + exception.Message); return false; }
        finally { busy = false; UseWaitCursor = false; run.Enabled = simulate.Enabled = true; ShowSummary(); }
    }

    private void Append(string line) => log.AppendText(line + Environment.NewLine);
}
