# Windows desktop integration exercise. Uses temporary files and an invisible WinForms window.
param([ValidateSet(75,100,125,200)][int]$Scale = 125)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dir = Join-Path $root 'dist\panel-tests'
$csc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $csc)) { $csc = "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
& (Join-Path $root 'build.ps1') -Out "$dir\orclfx.exe"
& $csc /nologo /target:exe "/out:$dir\orclfx.tests.exe" "/r:$dir\orclfx.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$PSScriptRoot\PanelReview.cs"
if ($LASTEXITCODE) { throw 'Panel tests failed to compile' }
$old = $env:ORCL_TEST_SCALE
try {
    $env:ORCL_TEST_SCALE = "$Scale"
    & "$dir\orclfx.tests.exe" --restart
    if ($LASTEXITCODE) { throw 'Panel review failed' }
}
finally { $env:ORCL_TEST_SCALE = $old }
