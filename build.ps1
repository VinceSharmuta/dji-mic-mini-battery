param(
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not [Environment]::Is64BitOperatingSystem -or -not (Test-Path -LiteralPath $compiler)) {
    throw 'Windows x64 with .NET Framework 4.x is required (4.8 recommended).'
}
$bin = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $bin -Force | Out-Null
$source = Join-Path $PSScriptRoot 'src\MicMini.cs'
$icon = Join-Path $PSScriptRoot 'assets\BatteryLogo.ico'
$exe = Join-Path $bin 'DJI_Mic_Mini_Battery_v1.1.0.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /warnaserror+ /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/win32icon:$icon" "/resource:$icon,MicMini.BatteryLogo.ico" "/out:$exe" $source
if ($LASTEXITCODE -ne 0) { throw "Build failed: $LASTEXITCODE" }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'THIRD_PARTY_NOTICES.txt') -Destination $bin -Force
Get-FileHash -LiteralPath $exe -Algorithm SHA256 | Format-List
if ($Test) {
    $testExe = Join-Path $bin 'MicMiniExactTests.exe'
    $testSource = Join-Path $PSScriptRoot 'tests\MicMiniExactTests.cs'
    & $compiler /nologo /target:exe /platform:x64 /optimize+ /warn:4 /codepage:65001 /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "/out:$testExe" $testSource
    if ($LASTEXITCODE -ne 0) { throw "Test build failed: $LASTEXITCODE" }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Tests failed: $LASTEXITCODE" }
}
