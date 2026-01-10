using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

class Program
{
    const int RT_DIALOG = 5;
    const int DIALOG_ID = 110;
    const int LOAD_LIBRARY_AS_DATAFILE = 0x00000002;

    const string SERVICE_NAME = "chromoting";
    const string HOST_PROCESS = "remoting_host";
    const string MESSAGING_HOST_PROCESS = "remoting_native_messaging_host";

    static readonly short TARGET_CX = 145;
    static readonly short TARGET_CY = 24;

    static void Main()
    {
        string dllPath =
            @"C:\Program Files (x86)\Google\Chrome Remote Desktop\CurrentVersion\remoting_core.dll";

        Console.WriteLine("Chrome Remote Desktop Dialog Patcher\n");

        if (!File.Exists(dllPath))
        {
            Console.WriteLine("Chrome Remote Desktop NOT installed.");
            Pause();
            return;
        }

        Console.WriteLine("Chrome Remote Desktop detected.");

        BackupDll(dllPath);

        StopServiceSafe(SERVICE_NAME);
        KillProcessByName(HOST_PROCESS);
        KillProcessByName(MESSAGING_HOST_PROCESS);

        FileSecurity originalAcl = new FileInfo(dllPath).GetAccessControl();

        try
        {
            GrantAdminsFullControl(dllPath);
            PatchDll(dllPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine("ERROR: " + ex.Message);
        }
        finally
        {
            new FileInfo(dllPath).SetAccessControl(originalAcl);
            Console.WriteLine("Permissions restored.");
            StartServiceSafe(SERVICE_NAME);
        }

        Console.WriteLine("\nFinished.");
        Pause();
    }

    // ================= PATCH =================

    static void PatchDll(string dllPath)
    {
        List<ushort> langs = GetDialogLanguages(dllPath);

        if (langs.Count == 0)
        {
            Console.WriteLine("Dialog not found.");
            return;
        }

        Console.WriteLine($"Found dialog in {langs.Count} languages.");

        IntPtr hUpdate = BeginUpdateResource(dllPath, false);
        if (hUpdate == IntPtr.Zero)
            throw new Exception("BeginUpdateResource failed.");

        foreach (ushort lang in langs)
        {
            byte[] original = LoadDialog(dllPath, lang);
            byte[] patched = PatchDialogSize(original);

            UpdateResource(
                hUpdate,
                (IntPtr)RT_DIALOG,
                (IntPtr)DIALOG_ID,
                lang,
                patched,
                patched.Length);

            Console.WriteLine($"Patched language {lang}");
        }

        EndUpdateResource(hUpdate, false);
        Console.WriteLine("All languages patched.");
    }

    static byte[] PatchDialogSize(byte[] data)
    {
        byte[] copy = (byte[])data.Clone();

        // DIALOGEX signature check
        if (BitConverter.ToUInt16(copy, 0) != 0x0001 ||
            BitConverter.ToUInt16(copy, 2) != 0xFFFF)
            throw new Exception("Not a valid DIALOGEX resource.");

        // cx/cy are always WORD aligned — scan safely
        for (int i = 0; i <= copy.Length - 4; i += 2)
        {
            short cx = BitConverter.ToInt16(copy, i);
            short cy = BitConverter.ToInt16(copy, i + 2);

            if (cx == TARGET_CX && cy == TARGET_CY)
            {
                BitConverter.GetBytes((short)0).CopyTo(copy, i);
                BitConverter.GetBytes((short)0).CopyTo(copy, i + 2);
                return copy;
            }
        }

        throw new Exception("Dialog dimensions not found.");
    }

    // ================= SERVICES =================

    static void StopServiceSafe(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            if (sc.Status != ServiceControllerStatus.Stopped)
            {
                Console.WriteLine("Stopping service...");
                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
            }
        }
        catch { }
    }

    static void StartServiceSafe(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            if (sc.Status == ServiceControllerStatus.Stopped)
            {
                Console.WriteLine("Starting service...");
                sc.Start();
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
            }
        }
        catch { }
    }

    static void KillProcessByName(string name)
    {
        foreach (var p in Process.GetProcessesByName(name))
        {
            try
            {
                Console.WriteLine($"Killing {p.ProcessName} ({p.Id})");
                p.Kill(true);
                p.WaitForExit();
            }
            catch { }
        }
    }

    // ================= FILE / ACL =================

    static void BackupDll(string dllPath)
    {
        string backupPath = Path.Combine(
            Path.GetDirectoryName(dllPath)!,
            "remoting_core_original.dll");

        if (!File.Exists(backupPath))
        {
            File.Copy(dllPath, backupPath);
            Console.WriteLine("Backup created.");
        }
        else
        {
            Console.WriteLine("Backup already exists.");
        }
    }

    static void GrantAdminsFullControl(string filePath)
    {
        FileInfo fi = new FileInfo(filePath);
        FileSecurity fs = fi.GetAccessControl();

        var adminSid = new SecurityIdentifier(
            WellKnownSidType.BuiltinAdministratorsSid, null);

        fs.SetOwner(adminSid);
        fs.AddAccessRule(new FileSystemAccessRule(
            adminSid,
            FileSystemRights.FullControl,
            AccessControlType.Allow));

        fi.SetAccessControl(fs);
        Console.WriteLine("Temporary full control granted.");
    }

    // ================= RESOURCE =================

    static List<ushort> GetDialogLanguages(string dllPath)
    {
        List<ushort> langs = new();
        IntPtr hMod = LoadLibraryEx(dllPath, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE);

        EnumResourceLanguages(
            hMod,
            (IntPtr)RT_DIALOG,
            (IntPtr)DIALOG_ID,
            (h, t, n, lang, l) =>
            {
                langs.Add(lang);
                return true;
            },
            IntPtr.Zero);

        FreeLibrary(hMod);
        return langs;
    }

    static byte[] LoadDialog(string dllPath, ushort lang)
    {
        IntPtr hMod = LoadLibraryEx(dllPath, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE);
        IntPtr hRes = FindResourceEx(hMod, (IntPtr)RT_DIALOG, (IntPtr)DIALOG_ID, lang);
        IntPtr hData = LoadResource(hMod, hRes);
        IntPtr ptr = LockResource(hData);
        int size = SizeofResource(hMod, hRes);

        byte[] data = new byte[size];
        Marshal.Copy(ptr, data, 0, size);

        FreeLibrary(hMod);
        return data;
    }

    // ================= UTIL =================

    static void Pause()
    {
        Console.WriteLine("\nPress any key to exit...");
        Console.ReadKey(true);
    }

    // ================= WIN32 =================

    delegate bool EnumResLangProc(
        IntPtr hModule,
        IntPtr lpType,
        IntPtr lpName,
        ushort wLanguage,
        IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr BeginUpdateResource(string pFileName, bool bDeleteExistingResources);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool UpdateResource(
        IntPtr hUpdate,
        IntPtr lpType,
        IntPtr lpName,
        ushort wLanguage,
        byte[] lpData,
        int cbData);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool EndUpdateResource(IntPtr hUpdate, bool fDiscard);

    [DllImport("kernel32.dll")]
    static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, int dwFlags);

    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr hModule);

    [DllImport("kernel32.dll")]
    static extern IntPtr FindResourceEx(IntPtr hModule, IntPtr lpType, IntPtr lpName, ushort wLanguage);

    [DllImport("kernel32.dll")]
    static extern IntPtr LoadResource(IntPtr hModule, IntPtr hResInfo);

    [DllImport("kernel32.dll")]
    static extern IntPtr LockResource(IntPtr hResData);

    [DllImport("kernel32.dll")]
    static extern int SizeofResource(IntPtr hModule, IntPtr hResInfo);

    [DllImport("kernel32.dll")]
    static extern bool EnumResourceLanguages(
        IntPtr hModule,
        IntPtr lpType,
        IntPtr lpName,
        EnumResLangProc lpEnumFunc,
        IntPtr lParam);
}
