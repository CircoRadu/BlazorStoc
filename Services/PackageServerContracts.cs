using BlazorStoc.Modules;
using MySqlConnector;

namespace BlazorStoc.Services;

// What the package server module (Modules/PackageServer) shares with the modules of proposals and bug reports, kept in the core so that no module refers to another: the modules of the items
// build their own packages and take packages in (IReportPackageSource, IReportPackageImporter), tell the server module when an item changes (IPackageSyncHook) and the panels ask it to send
// one item (IPackageUpload).

/// <summary>An answer of the package server operations for the user (not configured, the server does not answer, a refused token, a package that cannot be taken in): not a fault of a module.</summary>
public sealed class PackageServerOperationException(string message) : Exception(message), IExpectedAnswer;

public sealed record ReportPackage(int Id, string Number, string State, string Title, byte[] Zip);

public sealed record ReportRef(int Id, string Number, string State);

/// <summary>The proposals or the bug reports side of the package server: how the package of an item is built and which items there are.</summary>
public interface IReportPackageSource
{
    /// <summary>"propunere" or "bug": the kind of the queue and of the messages.</summary>
    string Kind { get; }
    /// <summary>The folder of the server: proposals or bugs.</summary>
    string Folder { get; }
    string Label { get; }
    /// <summary>The item is implemented / resolved: its package does not stay on the server.</summary>
    bool RemoveFromServer(string state);
    /// <summary>The package of an item, built with the rights of the user who is signed in (an author sees one's own item, a developer every item); null when the item is not there.</summary>
    Task<ReportPackage?> BuildAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Every item, read directly (no user needed): the background worker and the reconciliation use it.</summary>
    Task<IReadOnlyList<ReportRef>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>Takes a package of the server into the database as a new item (a developer, "Preia"); throws <see cref="PackageServerOperationException"/> with the reason when it cannot.</summary>
public interface IReportPackageImporter
{
    string Folder { get; }
    /// <summary>Returns the number of the new item.</summary>
    Task<string> ImportAsync(byte[] zip, string packageName, CancellationToken cancellationToken = default);
}

/// <summary>Sends the package of one item to the server now (the upload icon of the tables of proposals and bug reports); the answer is the message for the user.</summary>
public interface IPackageUpload
{
    Task<string> UploadAsync(string kind, int id, CancellationToken cancellationToken = default);
}

internal static class PackageRefs
{
    public static async Task<IReadOnlyList<ReportRef>> ReadAsync(IConfiguration configuration, string sql, CancellationToken cancellationToken)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand(sql, connection);
        var result = new List<ReportRef>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(new ReportRef(reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
        return result;
    }

    /// <summary>The line that opens the description of a taken item: the package it comes from.</summary>
    public static string Marker(string packageName) => $"[Preluat din {packageName}]";

    public static string Header(string marker, string who, string created, string state) => $"{marker} Autor inițial: {who}; creat: {created}; stare la preluare: {state}.\n\n";
}
