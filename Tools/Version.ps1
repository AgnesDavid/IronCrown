# Write the game version into the exe's Windows "Properties -> Details" page,
# then rebuild SHA256SUMS.txt (patching changes the exe bytes).
#
# Why this is a separate step and not done by the Unity build script:
# Tuanjie 1.9.2 does NOT put PlayerSettings.bundleVersion into the PE version
# resource (its properties page shows the engine version), and calling
# UpdateResource on the freshly built exe from *inside* the editor process fails
# with Win32 error 1359 (the build pipeline still has it open). Doing it from a
# separate process works - verified: FileVersion/ProductVersion/ProductName all
# come back correct.
#
# NOTE: keep this file pure ASCII (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Version.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Version.ps1 -Version 1.0.0.7
param(
    [string]$Exe = "",
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
if ([string]::IsNullOrEmpty($Exe)) { $Exe = Join-Path $root "Build\IronCrown.exe" }
if (-not (Test-Path $Exe)) { throw "exe not found: $Exe" }

# Default version comes from ProjectSettings (the engine's own field) - one source of truth.
if ([string]::IsNullOrEmpty($Version)) {
    $ps = Join-Path $root "ProjectSettings\ProjectSettings.asset"
    $m = Select-String -Path $ps -Pattern '^  bundleVersion: (.+)$' | Select-Object -First 1
    if (-not $m) { throw "cannot read bundleVersion from ProjectSettings.asset" }
    $Version = $m.Matches[0].Groups[1].Value.Trim()
}
if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "version must be 4 numeric parts: $Version" }

$src = @'
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;

public static class IronCrownExeVersion
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr BeginUpdateResource(string fileName, bool deleteExisting);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool UpdateResource(IntPtr h, IntPtr type, IntPtr name, ushort lang, byte[] data, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool EndUpdateResource(IntPtr h, bool discard);

    static void U16(List<byte> b, int v) { b.Add((byte)(v & 0xFF)); b.Add((byte)((v >> 8) & 0xFF)); }
    static void U32(List<byte> b, uint v) { for (int i = 0; i < 4; i++) b.Add((byte)((v >> (8 * i)) & 0xFF)); }
    static void Align(List<byte> b) { while (b.Count % 4 != 0) b.Add(0); }
    static void Key(List<byte> b, string s) { b.AddRange(Encoding.Unicode.GetBytes(s)); b.Add(0); b.Add(0); Align(b); }

    static int Begin(List<byte> b, int valueLen, int type, string key)
    {
        int start = b.Count; U16(b, 0); U16(b, valueLen); U16(b, type); Key(b, key); return start;
    }
    static void End(List<byte> b, int start)
    {
        Align(b);
        int len = b.Count - start;
        b[start] = (byte)(len & 0xFF); b[start + 1] = (byte)((len >> 8) & 0xFF);
    }
    static void Str(List<byte> b, string k, string v)
    {
        int start = b.Count; U16(b, 0); U16(b, v.Length + 1); U16(b, 1); Key(b, k); Key(b, v); End(b, start);
    }

    // VS_VERSIONINFO: fixed info + StringFileInfo(StringTable -> Strings) + VarFileInfo(Translation)
    public static byte[] Build(string version, string product, string company, string description, string copyright)
    {
        string[] p = version.Split('.');
        int v0 = int.Parse(p[0]), v1 = int.Parse(p[1]), v2 = int.Parse(p[2]), v3 = int.Parse(p[3]);

        var b = new List<byte>(2048);
        int root = Begin(b, 52, 0, "VS_VERSION_INFO");

        U32(b, 0xFEEF04BD); U32(b, 0x00010000);
        U32(b, (uint)((v0 << 16) | v1)); U32(b, (uint)((v2 << 16) | v3));
        U32(b, (uint)((v0 << 16) | v1)); U32(b, (uint)((v2 << 16) | v3));
        U32(b, 0x3F); U32(b, 0); U32(b, 0x00040004); U32(b, 1); U32(b, 0); U32(b, 0); U32(b, 0);
        Align(b);

        int sfi = Begin(b, 0, 1, "StringFileInfo");
        int tbl = Begin(b, 0, 1, "040904B0");
        Str(b, "CompanyName", company);
        Str(b, "FileDescription", description);
        Str(b, "FileVersion", version);
        Str(b, "InternalName", product);
        Str(b, "LegalCopyright", copyright);
        Str(b, "OriginalFilename", product + ".exe");
        Str(b, "ProductName", product);
        Str(b, "ProductVersion", version);
        End(b, tbl); End(b, sfi); Align(b);

        int vfi = Begin(b, 4, 1, "VarFileInfo");
        int vr = Begin(b, 4, 0, "Translation");
        U16(b, 0x0409); U16(b, 0x04B0);
        End(b, vr); End(b, vfi);
        End(b, root);

        return b.ToArray();
    }

    public static void Apply(string path, byte[] blob)
    {
        IntPtr h = BeginUpdateResource(path, false);
        if (h == IntPtr.Zero) throw new Exception("BeginUpdateResource failed: " + Marshal.GetLastWin32Error());

        // Drop the existing en-US table first. Do NOT delete every possible language here:
        // deleting a table that does not exist puts the updater in a bad state and the
        // following UpdateResource fails with 1359 ("An internal error occurred").
        UpdateResource(h, (IntPtr)16, (IntPtr)1, 0x0409, null, 0);

        bool ok = UpdateResource(h, (IntPtr)16, (IntPtr)1, 0x0409, blob, (uint)blob.Length);
        int err = ok ? 0 : Marshal.GetLastWin32Error();
        EndUpdateResource(h, !ok);
        if (!ok) throw new Exception("UpdateResource failed: " + err);
    }
}
'@
Add-Type -TypeDefinition $src -ErrorAction Stop

$blob = [IronCrownExeVersion]::Build($Version, "IronCrown", "IronCrown Studio",
    "IronCrown - real-time strategy", "Copyright (c) 2026")
[IronCrownExeVersion]::Apply($Exe, $blob)

$vi = (Get-Item $Exe).VersionInfo
Write-Output ("version resource: file=" + $vi.FileVersion + " product=" + $vi.ProductVersion +
              " name=" + $vi.ProductName + " company=" + $vi.CompanyName)
if ($vi.FileVersion -ne $Version) { throw "readback mismatch: expected $Version" }

# patching changed the exe -> rebuild the manifest
$buildDir = Split-Path -Parent $Exe
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add(("# IronCrown " + $Version + "  " + (Get-Date -Format "yyyy-MM-dd HH:mm:ss")))
Get-ChildItem $buildDir -Recurse -File | Sort-Object FullName | ForEach-Object {
    if ($_.Name -eq "SHA256SUMS.txt") { return }
    $h2 = (Get-FileHash -Algorithm SHA256 -Path $_.FullName).Hash.ToLowerInvariant()
    $rel = $_.FullName.Substring($buildDir.Length).TrimStart('\', '/')
    $lines.Add("$h2  $rel")
}
$out = Join-Path $buildDir "SHA256SUMS.txt"
Set-Content -Path $out -Value $lines -Encoding UTF8
Write-Output ("manifest updated: " + $out)
