using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ShortGuard.Core.Storage;

public static class FolderSecurity
{
    /// <summary>
    /// Makes the data folder readable and writable only by Windows itself (SYSTEM) and
    /// administrators. Children (standard users) cannot open, change or delete the database.
    /// </summary>
    public static void ProtectDataFolder(string path)
    {
        var dir = Directory.CreateDirectory(path);
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false); // drop inherited "Users" access

        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
        {
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null),
                FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        }
        dir.SetAccessControl(security);
    }
}
