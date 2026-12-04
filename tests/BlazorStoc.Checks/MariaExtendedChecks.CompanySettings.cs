using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // Setari -> Firma: the name of the firm (default until saved, spaces collapsed, empty and too long refused, administrator only, journaled with old and new value).
    private static async Task CompanySettingsAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var settings = new MariaCompanySettings(configuration, admin, audit);
        string? original = null;
        await using (var read = new MySqlCommand("SELECT name FROM company_settings WHERE id=1", probe)) original = await read.ExecuteScalarAsync() as string;
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        try
        {
            await using (var clear = new MySqlCommand("DELETE FROM company_settings WHERE id=1", probe)) await clear.ExecuteNonQueryAsync();
            Check(await settings.GetNameAsync() == CompanySettingsRules.DefaultName && await settings.GetSavedNameAsync() is null, "Without a saved name the default firm is used and the brand keeps its own name");
            var saved = await settings.SaveNameAsync("  Ext   Firma   Test SRL ");
            Check(saved == "Ext Firma Test SRL" && await settings.GetNameAsync() == "Ext Firma Test SRL" && await settings.GetSavedNameAsync() == "Ext Firma Test SRL", "The name is saved with the spaces collapsed and read back");
            await Rejects<ProductOperationException>(() => settings.SaveNameAsync("   "), "An empty name of the firm is refused");
            await Rejects<ProductOperationException>(() => settings.SaveNameAsync(new string('x', CompanySettingsRules.MaximumLength + 1)), "A name longer than the limit is refused");
            await settings.SaveNameAsync("Ext Firma Test SRL");   // unchanged: no second event
            var events = (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.CompanySettings && item.Action == AuditActions.EditCompanyName);
            Check(events == 1, "Changing the name is journaled once with its own action; saving the same name again adds nothing");
        }
        finally
        {
            await using var restore = original is null ? new MySqlCommand("DELETE FROM company_settings WHERE id=1", probe)
                : new MySqlCommand("INSERT INTO company_settings(id,name,updated_by,updated_utc) VALUES(1,@n,'','') ON DUPLICATE KEY UPDATE name=@n", probe);
            if (original is not null) restore.Parameters.AddWithValue("@n", original);
            await restore.ExecuteNonQueryAsync();
        }
    }
}
