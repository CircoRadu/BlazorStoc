using BlazorStoc.Updater;

// Amprentarea unui calculator de dezvoltare, fara proiect si fara aplicatie: face cheia de semnare (o singura data) si pune pe Desktop cererea de incredere (.bsr).
// Optiuni (pentru rulare fara dialog): --name <nume> --out <fisier.bsr> --key-dir <folder> --no-pause
return Run(args);

static int Run(string[] args)
{
    var name = Option(args, "name");
    var output = Option(args, "out");
    var keyFolder = Option(args, "key-dir");
    var pause = !args.Contains("--no-pause");
    try
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("BlazorStoc - amprentarea acestui calculator de dezvoltare");
        Console.WriteLine("---------------------------------------------------------");
        if (name is null)
        {
            Console.Write($"Numele calculatorului [{Environment.MachineName}]: ");
            var typed = Console.IsInputRedirected ? null : Console.ReadLine();
            name = string.IsNullOrWhiteSpace(typed) ? Environment.MachineName : typed.Trim();
        }
        if (TrustStatements.CheckName(name) is { } problem) throw new InvalidOperationException(problem);

        var store = new SigningKeyStore(keyFolder ?? SigningKeyStore.DefaultFolder);
        if (store.Exists) Console.WriteLine("Acest calculator are deja o cheie de semnare; ramane neschimbata.");
        else
        {
            store.Generate();
            Console.WriteLine($"Cheia de semnare a fost facuta in {store.Folder} (protejata cu contul Windows curent; nu iese de pe acest calculator).");
        }
        var fingerprint = SigningKeyStore.Fingerprint(store.LoadPublic());

        output ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), SafeName(name) + ".bsr");
        File.WriteAllText(output, TrustStatements.CreateRequest(store, name, DateTime.UtcNow), new System.Text.UTF8Encoding(false));

        Console.WriteLine();
        Console.WriteLine($"Calculator:  {name}");
        Console.WriteLine($"Amprenta:    {SigningKeyStore.Display(fingerprint)}");
        Console.WriteLine($"Fisierul:    {output}");
        Console.WriteLine();
        Console.WriteLine("Urmatorul pas: du fisierul .bsr pe un calculator deja de incredere si aproba-l acolo");
        Console.WriteLine("(Setari -> Dezvoltare -> Chei de amprentare -> Aprobare), sau cere administratorului serverului");
        Console.WriteLine("sa adauge amprenta de mai sus cu: BlazorStoc.Updater trust add <amprenta>.");
        Wait(pause);
        return 0;
    }
    catch (Exception exception)
    {
        Console.WriteLine();
        Console.WriteLine("Amprentarea nu a reusit: " + exception.Message);
        Wait(pause);
        return 1;
    }
}

static string? Option(string[] args, string key)
{
    var index = Array.IndexOf(args, "--" + key);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string SafeName(string name) => new string([.. name.Trim().Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-')]).Trim('-') is { Length: > 0 } text ? text : "calculator";

static void Wait(bool pause)
{
    if (!pause || Console.IsInputRedirected) return;
    Console.WriteLine();
    Console.Write("Apasa Enter pentru a inchide.");
    Console.ReadLine();
}
