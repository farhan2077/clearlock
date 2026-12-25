#if DEBUG
using System.Runtime.InteropServices;
using System.Text;
using Windows.Win32.Security;

namespace Clearlock;

/// <summary>Clearlock Dev only: finds which way of asking Windows works for this account.
/// Nothing about the password is kept, only yes or an error number for each way.</summary>
internal static unsafe partial class PasswordCheck
{
    /// <param name="nobody">Uses an account that doesn't exist, to try the code itself.</param>
    public static string TryEveryWay(char[] password, bool nobody = false)
    {
        try
        {
            var (domain, user) = nobody ? (".", "clearlock-nobody") : Account();
            var local = nobody ? user : Environment.UserName;
            const LOGON32_LOGON interactive = LOGON32_LOGON.LOGON32_LOGON_INTERACTIVE, network = LOGON32_LOGON.LOGON32_LOGON_NETWORK;
            var results = new StringBuilder($"length={password.Length - 1} ");
            void Report(string way, int error) => results.Append($"{way}={(error == 0 ? "YES" : error)} ");
            Report("account-interactive", Try(domain, user, password, interactive));
            Report("account-unlock", Try(domain, user, password, (LOGON32_LOGON)7));
            Report("account-network", Try(domain, user, password, network));
            Report("local-interactive", Try(".", local, password, interactive));
            Report("local-network", Try(".", local, password, network));
            Report("email-only", Try(null, user, password, interactive));
            Report("lsa-interactive", TryLsa(domain, user, password));
            return results.ToString().Trim();
        }
        catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        finally { Array.Clear(password); }
    }

    private static int Try(string? domain, string user, char[] password, LOGON32_LOGON type)
    {
        HANDLE token = default;
        fixed (char* d = domain, u = user, p = password)
        {
            if (!PInvoke.LogonUser(u, d, p, type, LOGON32_PROVIDER.LOGON32_PROVIDER_DEFAULT, &token)) return Marshal.GetLastWin32Error();
            PInvoke.CloseHandle(token);
            return 0;
        }
    }

    // The call Windows' own sign-in screen uses, with the same package.

    [StructLayout(LayoutKind.Sequential)] private struct Text { public ushort Length, Room; public nint Address; }
    [StructLayout(LayoutKind.Sequential)] private struct Credentials { public int Kind; public Text Domain, User, Password; }

    [DllImport("secur32.dll")] private static extern int LsaConnectUntrusted(nint* lsa);
    [DllImport("secur32.dll")] private static extern int LsaDeregisterLogonProcess(nint lsa);
    [DllImport("secur32.dll")] private static extern int LsaFreeReturnBuffer(void* buffer);
    [DllImport("secur32.dll")] private static extern int LsaLookupAuthenticationPackage(nint lsa, Text* name, uint* package);
    [DllImport("secur32.dll")] private static extern int LsaLogonUser(nint lsa, Text* origin, int type, uint package, void* info,
        uint size, void* groups, void* source, void** profile, uint* profileSize, long* id, nint* token, void* quotas, int* sub);
    [DllImport("advapi32.dll")] private static extern int LsaNtStatusToWinError(int status);

    private static int TryLsa(string domain, string user, char[] password)
    {
        nint lsa;
        var status = LsaConnectUntrusted(&lsa);
        if (status != 0) return LsaNtStatusToWinError(status);
        var letters = domain.Length + user.Length + password.Length - 1;
        var size = sizeof(Credentials) + letters * 2;
        var block = (byte*)NativeMemory.AllocZeroed((nuint)size);
        try
        {
            uint package;
            fixed (byte* name = "Negotiate\0"u8)
            {
                var text = new Text { Length = 9, Room = 10, Address = (nint)name };
                status = LsaLookupAuthenticationPackage(lsa, &text, &package);
                if (status != 0) return LsaNtStatusToWinError(status);
            }
            var next = (char*)(block + sizeof(Credentials));
            Text Put(ReadOnlySpan<char> value)
            {
                value.CopyTo(new Span<char>(next, value.Length));
                var made = new Text { Length = (ushort)(value.Length * 2), Room = (ushort)(value.Length * 2), Address = (nint)next };
                next += value.Length;
                return made;
            }
            var info = (Credentials*)block;
            info->Kind = 2; // KerbInteractiveLogon
            info->Domain = Put(domain);
            info->User = Put(user);
            info->Password = Put(password.AsSpan(0, password.Length - 1));
            byte* source = stackalloc byte[16], quotas = stackalloc byte[48];
            "Clearlok"u8.CopyTo(new Span<byte>(source, 8));
            void* profile = null;
            uint profileSize;
            long id;
            nint token = 0;
            int sub;
            fixed (byte* from = "Clearlock\0"u8)
            {
                var origin = new Text { Length = 9, Room = 10, Address = (nint)from };
                status = LsaLogonUser(lsa, &origin, 2, package, info, (uint)size, null, source, &profile, &profileSize, &id, &token, quotas, &sub);
            }
            if (profile != null) LsaFreeReturnBuffer(profile);
            if (token != 0) PInvoke.CloseHandle((HANDLE)token);
            return status == 0 ? 0 : LsaNtStatusToWinError(status);
        }
        finally
        {
            new Span<byte>(block, size).Clear();
            NativeMemory.Free(block);
            LsaDeregisterLogonProcess(lsa);
        }
    }
}
#endif
