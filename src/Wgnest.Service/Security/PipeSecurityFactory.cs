using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Wgnest.Service.Security;

internal static class PipeSecurityFactory
{
    // Measured reference DACL: Authenticated Users can read/write pipe data and
    // synchronize, but cannot change the DACL (0x40000) or owner (0x80000).
    internal const int AuthenticatedUsersAccessMask = 0x12019F;

    internal static PipeSecurity Create()
    {
        var security = new PipeSecurity();
        var currentUser = WindowsIdentity.GetCurrent().User;
        var isLocalSystem = currentUser is not null
            && currentUser.IsWellKnown(WellKnownSidType.LocalSystemSid);

        // A normal user cannot assign ownership to BUILTIN\Administrators without
        // SeRestorePrivilege. LocalSystem can, so production gets the exact
        // O:BAG:SY owner/group; unelevated tests still get the same DACL.
        if (isLocalSystem)
        {
            security.SetOwner(new SecurityIdentifier(
                WellKnownSidType.BuiltinAdministratorsSid,
                null));
            security.SetGroup(new SecurityIdentifier(
                WellKnownSidType.LocalSystemSid,
                null));
        }

        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            (PipeAccessRights)AuthenticatedUsersAccessMask,
            AccessControlType.Allow));

        return security;
    }
}
