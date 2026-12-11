using System.Runtime.InteropServices;
using System.Security.Principal;

namespace ShortGuard.Core.Admin;

/// <summary>A Windows account on this PC.</summary>
public sealed record AccountInfo(string Sid, string Name, bool IsAdmin);

public interface ILocalAccounts
{
    /// <summary>Enabled, real (not built-in) Windows accounts on this PC.</summary>
    IReadOnlyList<AccountInfo> GetAccounts();
}

/// <summary>Lists the PC's Windows accounts using the Windows network-management API.</summary>
public sealed partial class LocalAccounts : ILocalAccounts
{
    private const int UF_ACCOUNTDISABLE = 0x0002;
    private const int UF_NORMAL_ACCOUNT = 0x0200;
    private const int FILTER_NORMAL_ACCOUNT = 0x0002;
    private const int MAX_PREFERRED_LENGTH = -1;

    // Built-in accounts that are never real people: Administrator (500), Guest (501),
    // DefaultAccount (503), WDAGUtilityAccount (504).
    private static readonly HashSet<string> BuiltInRids = ["500", "501", "503", "504"];

    public IReadOnlyList<AccountInfo> GetAccounts()
    {
        var admins = AdministratorSids();
        var result = new List<AccountInfo>();
        foreach (var (name, flags) in EnumerateUsers())
        {
            if ((flags & UF_ACCOUNTDISABLE) != 0 || (flags & UF_NORMAL_ACCOUNT) == 0)
                continue;

            string sid;
            try
            {
                sid = ((SecurityIdentifier)new NTAccount(Environment.MachineName, name).Translate(typeof(SecurityIdentifier))).Value;
            }
            catch (IdentityNotMappedException)
            {
                continue;
            }

            if (BuiltInRids.Contains(sid[(sid.LastIndexOf('-') + 1)..]))
                continue;

            result.Add(new AccountInfo(sid, name, admins.Contains(sid)));
        }
        return result.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<(string Name, int Flags)> EnumerateUsers()
    {
        var list = new List<(string, int)>();
        var resume = 0;
        int status;
        do
        {
            status = NetUserEnum(null, 1, FILTER_NORMAL_ACCOUNT, out var buffer, MAX_PREFERRED_LENGTH, out var read, out _, ref resume);
            if (status != 0 && status != 234 /* ERROR_MORE_DATA */)
                break;
            try
            {
                var size = Marshal.SizeOf<USER_INFO_1>();
                for (var i = 0; i < read; i++)
                {
                    var info = Marshal.PtrToStructure<USER_INFO_1>(buffer + i * size);
                    if (info.usri1_name is not null)
                        list.Add((info.usri1_name, info.usri1_flags));
                }
            }
            finally
            {
                NetApiBufferFree(buffer);
            }
        } while (status == 234);
        return list;
    }

    private static HashSet<string> AdministratorSids()
    {
        var sids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The Administrators group's name depends on the Windows language, so find it by its fixed SID.
        var groupName = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
            .Translate(typeof(NTAccount)).Value;
        groupName = groupName[(groupName.IndexOf('\\') + 1)..];

        var resume = IntPtr.Zero;
        var status = NetLocalGroupGetMembers(null, groupName, 0, out var buffer, MAX_PREFERRED_LENGTH, out var read, out _, ref resume);
        if (status != 0)
            return sids;
        try
        {
            var size = Marshal.SizeOf<LOCALGROUP_MEMBERS_INFO_0>();
            for (var i = 0; i < read; i++)
            {
                var info = Marshal.PtrToStructure<LOCALGROUP_MEMBERS_INFO_0>(buffer + i * size);
                sids.Add(new SecurityIdentifier(info.lgrmi0_sid).Value);
            }
        }
        finally
        {
            NetApiBufferFree(buffer);
        }
        return sids;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct USER_INFO_1
    {
        public string? usri1_name;
        public string? usri1_password;
        public int usri1_password_age;
        public int usri1_priv;
        public string? usri1_home_dir;
        public string? usri1_comment;
        public int usri1_flags;
        public string? usri1_script_path;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LOCALGROUP_MEMBERS_INFO_0
    {
        public IntPtr lgrmi0_sid;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetUserEnum(string? server, int level, int filter, out IntPtr buffer, int prefMaxLen,
        out int entriesRead, out int totalEntries, ref int resumeHandle);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetLocalGroupGetMembers(string? server, string groupName, int level, out IntPtr buffer,
        int prefMaxLen, out int entriesRead, out int totalEntries, ref IntPtr resumeHandle);

    [DllImport("netapi32.dll")]
    private static extern int NetApiBufferFree(IntPtr buffer);
}
