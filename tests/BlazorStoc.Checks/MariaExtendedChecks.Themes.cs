using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // Setari -> Teme: the global theme (defaults until saved, values normalised, administrator only, journaled once per change with old and new value of each layer).
    private static async Task ThemeSettingsAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var settings = new MariaAppThemeSettings(configuration, admin, audit);
        (string Mode, string Palette, string Decor)? original = null;
        await using (var read = new MySqlCommand("SELECT mode, palette, decor FROM app_theme_settings WHERE id=1", probe))
        await using (var reader = await read.ExecuteReaderAsync())
            if (await reader.ReadAsync()) original = (reader.GetString(0), reader.GetString(1), reader.GetString(2));
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        try
        {
            await using (var clear = new MySqlCommand("DELETE FROM app_theme_settings WHERE id=1", probe)) await clear.ExecuteNonQueryAsync();
            Check(await settings.GetAsync() == new AppTheme(), "Without a saved theme the defaults apply (light, original palette, no decor)");
            var saved = await settings.SaveAsync(new AppTheme("dark", "salvie", "craciun"));
            Check(saved == new AppTheme("dark", "salvie", "craciun") && await settings.GetAsync() == saved, "The global theme is saved and read back");
            var cleaned = await settings.SaveAsync(new AppTheme("blue", "nope", "x"));
            Check(cleaned == new AppTheme(), "Unknown values are saved as the defaults, never as they came");
            await settings.SaveAsync(new AppTheme("dark", "lavanda", "none"));
            await settings.SaveAsync(new AppTheme("dark", "lavanda", "none"));   // unchanged: no second event
            var events = (await audit.GetEventsAsync()).Where(item => item.TimestampUtc > since && item.EntityType == AuditEntities.ThemeSettings && item.Action == AuditActions.EditGlobalTheme).ToList();
            Check(events.Count == 3, "Each change of the global theme is journaled once with its own action; saving the same theme again adds nothing");
            Check(events.Any(item => (item.Details ?? "").Contains("Paletă") && (item.Details ?? "").Contains("Lavandă")), "The journal names the layer and the old and new values");
        }
        finally
        {
            await using var restore = original is null ? new MySqlCommand("DELETE FROM app_theme_settings WHERE id=1", probe)
                : new MySqlCommand("INSERT INTO app_theme_settings(id,mode,palette,decor,updated_by,updated_utc) VALUES(1,@m,@p,@d,'','') ON DUPLICATE KEY UPDATE mode=@m,palette=@p,decor=@d", probe);
            if (original is { } value) { restore.Parameters.AddWithValue("@m", value.Mode); restore.Parameters.AddWithValue("@p", value.Palette); restore.Parameters.AddWithValue("@d", value.Decor); }
            await restore.ExecuteNonQueryAsync();
        }
    }
}
