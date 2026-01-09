using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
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
    const string HOST_PROCESS = "remoting_native_messaging_host";

    static void Main()
    {
        string dllPath =
            @"C:\Program Files (x86)\Google\Chrome Remote Desktop\CurrentVersion\remoting_core.dll";

        if (!File.Exists(dllPath))
        {
            Console.WriteLine("Chrome Remote Desktop is NOT installed.");
            return;
        }

        Console.WriteLine("Chrome Remote Desktop detected.");

        StopServiceSafe(SERVICE_NAME);
        KillProcessByName(HOST_PROCESS);

        // Save original ACL
        FileInfo fileInfo = new FileInfo(dllPath);
        FileSecurity originalAcl = fileInfo.GetAccessControl();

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
            // Restore ACL
            fileInfo.SetAccessControl(originalAcl);
            Console.WriteLine("Permissions restored.");

            StartServiceSafe(SERVICE_NAME);
        }

        Console.WriteLine("Finished.");
    }

    // ================= PATCH LOGIC =================

    static void PatchDll(string dllPath)
    {
        var langs = GetDialogLanguages(dllPath);
        if (langs.Count == 0)
        {
            Console.WriteLine("Dialog not found. Nothing to patch.");
            return;
        }

        IntPtr hUpdate = BeginUpdateResource(dllPath, false);
        if (hUpdate == IntPtr.Zero)
            throw new Exception("BeginUpdateResource failed");

        foreach (ushort lang in langs)
        {
            byte[] data = LoadDialog(dllPath, lang);
            byte[] patched = PatchSize(data);

            bool ok = UpdateResource(
                hUpdate,
                (IntPtr)RT_DIALOG,
                (IntPtr)DIALOG_ID,
                lang,
                patched,
                patched.Length);

            Console.WriteLine($"Lang {lang}: {(ok ? "OK" : "FAIL")}");
        }

        EndUpdateResource(hUpdate, false);
        Console.WriteLine("Patch complete.");
    }

    static byte[] PatchSize(byte[] data)
    {
        byte[] copy = (byte[])data.Clone();

        if (BitConverter.ToUInt16(copy, 2) != 0xFFFF)
            throw new Exception("Not DIALOGEX");

        short targetCx = 145;
        short targetCy = 24;

        for (int i = 0; i < copy.Length - 4; i += 2)
        {
            short cx = BitConverter.ToInt16(copy, i);
            short cy = BitConverter.ToInt16(copy, i + 2);

            if (cx == targetCx && cy == targetCy)
            {
                BitConverter.GetBytes((short)0).CopyTo(copy, i);
                BitConverter.GetBytes((short)0).CopyTo(copy, i + 2);
                return copy;
            }
        }

        throw new Exception("cx/cy not found");
    }

    // ================= SERVICE / PROCESS =================

    static void StopServiceSafe(string name)
    {
        using var sc = new ServiceController(name);
        if (sc.Status == ServiceControllerStatus.Running ||
            sc.Status == ServiceControllerStatus.StartPending)
        {
            Console.WriteLine("Stopping service...");
            sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
        }
    }

    static void StartServiceSafe(string name)
    {
        using var sc = new ServiceController(name);
        if (sc.Status == ServiceControllerStatus.Stopped)
        {
            Console.WriteLine("Starting service...");
            sc.Start();
            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
        }
    }

    static void KillProcessByName(string name)
    {
        foreach (var p in Process.GetProcessesByName(name))
        {
            try
            {
                Console.WriteLine($"Killing {p.ProcessName} (PID {p.Id})");
                p.Kill(true);
                p.WaitForExit();
            }
            catch { }
        }
    }

    // ================= PERMISSIONS =================

    static void GrantAdminsFullControl(string filePath)
    {
        FileInfo fileInfo = new FileInfo(filePath);
        FileSecurity security = fileInfo.GetAccessControl();

        var adminSid = new SecurityIdentifier(
            WellKnownSidType.BuiltinAdministratorsSid, null);

        security.SetOwner(adminSid);

        security.AddAccessRule(new FileSystemAccessRule(
            adminSid,
            FileSystemRights.FullControl,
            AccessControlType.Allow));

        fileInfo.SetAccessControl(security);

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

    // ================= WIN32 =================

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

    delegate bool EnumResLangProc(
        IntPtr hModule,
        IntPtr lpType,
        IntPtr lpName,
        ushort wLanguage,
        IntPtr lParam);

    [DllImport("kernel32.dll")]
    static extern bool EnumResourceLanguages(
        IntPtr hModule,
        IntPtr lpType,
        IntPtr lpName,
        EnumResLangProc lpEnumFunc,
        IntPtr lParam);
}
