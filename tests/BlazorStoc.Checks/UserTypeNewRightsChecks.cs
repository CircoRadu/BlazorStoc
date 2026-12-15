using BlazorStoc.Components.Shared;
using BlazorStoc.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorStoc.Checks;

// PROP-0073: the editor of a user type lists the rights an ordinary user has by default that the type lacks (functions added after the type was made),
// adds them only when the administrator asks, and never offers the administrator-only ones.
public static class UserTypeNewRightsChecks
{
    private sealed class LackingRepository : IUserTypeRepository
    {
        private static readonly string[] Lacking = ["efactura.view", "efactura.add", "vehicule.view"];
        private static readonly UserTypeSummary Type = new(2, AccessRoles.LimitedUser, "Lucru curent", true, 1, Permissions.DefaultUserKeys.Count - Lacking.Length, 0);
        public Task<IReadOnlyList<UserTypeSummary>> GetTypesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<UserTypeSummary>>([Type]);
        public Task<UserTypeDetail?> GetAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult<UserTypeDetail?>(new UserTypeDetail(Type, new HashSet<string>(Permissions.DefaultUserKeys.Except(Lacking))));
        public Task<UserTypeDetail> CreateAsync(UserTypeInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<UserTypeDetail> UpdateAsync(UserTypeDetail original, UserTypeInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(UserTypeDetail original, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    public static void Run(Action<bool, string> check)
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddScoped<UnsavedChanges>();
        context.Services.AddSingleton<IUserTypeRepository>(new LackingRepository());
        context.Services.AddSingleton<IAccessControl>(new TestAccessControl(true, "rights.admin"));
        var cut = context.Render<UserTypesPanel>();
        cut.WaitForAssertion(() => cut.Find("button.row-icon.edit"), TimeSpan.FromSeconds(10));
        cut.Find("button.row-icon.edit").Click();
        cut.WaitForAssertion(() => cut.Find("#user-type-new-rights"), TimeSpan.FromSeconds(10));
        var listed = cut.Find("#user-type-new-rights").TextContent;
        check(cut.Find("#user-type-new-count").TextContent == "3" && listed.Contains("Preluare RO-eFactura") && listed.Contains("Vehicule") && !listed.Contains("Utilizatori -") && !listed.Contains("Setari: Backup"),
            "User type editor: the defaults the type lacks are listed as new rights (3 here), administrator-only ones never");
        cut.Find("#user-type-add-new").Click();
        check(cut.FindAll("#user-type-new-rights").Count == 0, "User type editor: adding all the new rights empties the list (saved only with the type)");
    }
}
