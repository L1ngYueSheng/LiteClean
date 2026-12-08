$ErrorActionPreference = "Stop"

$cscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $cscPath)) {
    Write-Error "Cannot find csc.exe at $cscPath"
    exit 1
}

$srcFiles = Get-ChildItem -Path (Join-Path $PSScriptRoot "src") -Filter "*.cs" | ForEach-Object { $_.FullName }
if ($srcFiles.Count -eq 0) {
    Write-Error "No C# source files found under src\"
    exit 1
}

$outExe = Join-Path $PSScriptRoot "LiteClean.exe"

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/codepage:65001",
    "/utf8output",
    "/warn:4",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/out:$outExe"
) + $srcFiles

Write-Host "Compiling LiteClean.exe..."
& $cscPath @argsList
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$info = Get-Item $outExe
Write-Host ("Build succeeded: {0} ({1:N2} KB)" -f $info.FullName, ($info.Length / 1024.0))
