using System.Security.Principal;
using ShortGuard.Core.Admin;

namespace ShortGuard.Core.Tests;

/// <summary>Runs against the real Windows accounts of the PC running the tests.</summary>
public class LocalAccountsTests
{
    [Fact]
    public void Finds_the_current_user_and_skips_built_in_accounts()
    {
        var accounts = new LocalAccounts().GetAccounts();
        var me = WindowsIdentity.GetCurrent().User!.Value;

        Assert.Contains(accounts, a => a.Sid == me);
        Assert.DoesNotContain(accounts, a => a.Sid.EndsWith("-500") || a.Sid.EndsWith("-501")
                                            || a.Sid.EndsWith("-503") || a.Sid.EndsWith("-504"));
    }
}
