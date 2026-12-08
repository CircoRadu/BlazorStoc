using Microsoft.Extensions.Configuration;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // The "usual" property of a day type (PROP-0068): a new type is saved as not usual or usual as asked, the property can be switched later and is kept by the register.
    private static async Task PontajTypeUsualAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var created = await repository.SaveDayTypeAsync(new PontajDayType(0, "Neuzual " + suffix, ("X" + suffix)[..6], "gri", PontajHoursModes.WholeDay, 0, false, true));
        try
        {
            Check(!created.IsCommon && !(await repository.GetDayTypesAsync()).Single(item => item.Id == created.Id).IsCommon, "A new day type saved as not usual stays not usual");
            await repository.SaveDayTypeAsync(created with { IsCommon = true });
            Check((await repository.GetDayTypesAsync()).Single(item => item.Id == created.Id).IsCommon, "Switching a day type to usual is kept");
            await repository.SaveDayTypeAsync(created with { IsCommon = false });
            Check(!(await repository.GetDayTypesAsync()).Single(item => item.Id == created.Id).IsCommon, "Switching a day type back to not usual is kept");
            var common = (await repository.GetDayTypesAsync()).Where(item => item.Code is "L" or "CO").ToList();
            Check(common.Count == 2 && common.All(item => item.IsCommon), "The usual types of the labour law start as usual");
        }
        finally { await repository.DeleteDayTypeAsync(created); }
    }
}
