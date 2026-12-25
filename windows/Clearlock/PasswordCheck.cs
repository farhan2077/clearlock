using System.Runtime.InteropServices;
using Windows.Win32.NetworkManagement.NetManagement;
using Windows.Win32.Security;
using Windows.Win32.Security.Authentication.Identity;

namespace Clearlock;

/// <summary>Checks the password of the Windows account that's signed in.</summary>
internal static unsafe partial class PasswordCheck
{
    /// <summary>Error from the last check, for diagnosing accounts it doesn't work with.</summary>
    public static int LastError { get; private set; }

    /// <summary>Wipes the password when done. Slow, so never on the UI thread.</summary>
    public static bool Verify(char[] password)
    {
        try
        {
            var (domain, user) = Account();
            HANDLE token = default;
            fixed (char* d = domain, u = user, p = password)
            {
                var ok = PInvoke.LogonUser(u, d, p, LOGON32_LOGON.LOGON32_LOGON_INTERACTIVE,
                    LOGON32_PROVIDER.LOGON32_PROVIDER_DEFAULT, &token);
                LastError = ok ? 0 : Marshal.GetLastWin32Error();
                if (ok) PInvoke.CloseHandle(token);
                return ok;
            }
        }
        finally { Array.Clear(password); }
    }

    /// <summary>A Microsoft account signs in with its email address; other accounts with their name.</summary>
    public static (string Domain, string User) Account()
    {
        byte* data = null;
        try
        {
            if (PInvoke.NetUserGetInfo(null, Environment.UserName, 24, out data) == 0 && data != null)
            {
                var info = (USER_INFO_24*)data;
                if (info->usri24_internet_identity) 
                    return (info->usri24_internet_provider_name.ToString(), info->usri24_internet_principal_name.ToString());
            }
        }
        finally { if (data != null) PInvoke.NetApiBufferFree(data); }
        Span<char> name = stackalloc char[512];
        var size = (uint)name.Length;
        if (PInvoke.GetUserNameEx(EXTENDED_NAME_FORMAT.NameSamCompatible, name, ref size))
        {
            var full = new string(name[..(int)size]);
            var slash = full.IndexOf('\\');
            if (slash > 0) return (full[..slash], full[(slash + 1)..]);
        }
        return (Environment.UserDomainName, Environment.UserName);
    }
}
