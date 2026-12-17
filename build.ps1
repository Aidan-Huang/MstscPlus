$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$objDir = Join-Path $root 'obj'
$binDir = Join-Path $root 'bin'

if (-not (Test-Path $objDir)) { New-Item -ItemType Directory -Path $objDir -Force | Out-Null }
if (-not (Test-Path $binDir)) { New-Item -ItemType Directory -Path $binDir -Force | Out-Null }

$interopDll = Join-Path $objDir 'MSTSCLib.dll'
$appIcon = Join-Path $root 'app.ico'
$genIconScript = Join-Path $root 'generate_icon.ps1'
$outExe = Join-Path $binDir 'MstscPlus.exe'
$looseDllInBin = Join-Path $binDir 'MSTSCLib.dll'

if (Test-Path $looseDllInBin) { Remove-Item $looseDllInBin -Force }
if (Test-Path $interopDll) { Remove-Item $interopDll -Force }
if (Test-Path $outExe) { Remove-Item $outExe -Force }

Write-Host '[0/3] Generating multi-resolution app.ico...'
& $genIconScript -OutPath $appIcon
if (-not (Test-Path $appIcon)) {
    throw "Failed to generate $appIcon"
}

Write-Host '[1/3] Generating MSTSCLib.dll interop assembly from mstscax.dll...'

Add-Type -TypeDefinition @"
using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

public class MstscTlbExporter : ITypeLibImporterNotifySink
{
    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode)]
    public static extern int LoadTypeLibEx(string strTypeLibName, int regKind, out ITypeLib pptlib);

    public void ReportEvent(ImporterEventKind eventKind, int eventCode, string eventMsg)
    {
    }

    public Assembly ResolveRef(object typeLib)
    {
        return null;
    }

    public static void Export(string dllPath, string outputPath)
    {
        ITypeLib tlb;
        int hr = LoadTypeLibEx(dllPath, 2, out tlb);
        if (hr != 0 || tlb == null)
        {
            throw new COMException("LoadTypeLibEx failed", hr);
        }
        TypeLibConverter conv = new TypeLibConverter();
        MstscTlbExporter sink = new MstscTlbExporter();
        AssemblyBuilder asm = conv.ConvertTypeLibToAssembly(tlb, outputPath, 0, sink, null, null, "MSTSCLib", null);
        asm.Save(System.IO.Path.GetFileName(outputPath));
    }
}
"@

$mstscax = Join-Path $env:SystemRoot 'System32\mstscax.dll'
if (-not (Test-Path $mstscax)) {
    throw "Cannot find $mstscax"
}

Push-Location $objDir
try {
    [MstscTlbExporter]::Export($mstscax, $interopDll)
} finally {
    Pop-Location
}

if (-not (Test-Path $interopDll)) {
    throw "Failed to generate $interopDll"
}
Write-Host "    Generated: $interopDll"

Write-Host '[2/3] Compiling MstscPlus.exe with csc.exe...'
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    throw "Cannot find $csc"
}

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/warn:4',
    '/codepage:65001',
    "/win32manifest:$(Join-Path $root 'app.manifest')",
    "/win32icon:$appIcon",
    "/reference:$interopDll",
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Security.dll',
    "/resource:$interopDll,MSTSCLib.dll",
    "/out:$outExe",
    (Join-Path $root 'Program.cs'),
    (Join-Path $root 'RdpConnectionConfig.cs'),
    (Join-Path $root 'CredentialStore.cs'),
    (Join-Path $root 'VirtualDesktopHelper.cs'),
    (Join-Path $root 'RdpHostControl.cs'),
    (Join-Path $root 'ConnectDialog.cs'),
    (Join-Path $root 'FullScreenBarForm.cs'),
    (Join-Path $root 'RdpSessionForm.cs')
)

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

Write-Host '[3/3] Verifying single-file output...'
if (-not (Test-Path $outExe)) {
    throw "Output binary not found: $outExe"
}
if (Test-Path $looseDllInBin) {
    throw "Unexpected loose MSTSCLib.dll found in $binDir"
}

$binFiles = Get-ChildItem $binDir -File
Write-Host "Build succeeded. bin\ contents:"
$binFiles | ForEach-Object { Write-Host "  - $($_.Name) ($($_.Length) bytes)" }
