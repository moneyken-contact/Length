param(
    [string]$OutputPath = (Join-Path $PSScriptRoot 'Length.exe')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$icon = Join-Path $PSScriptRoot 'Length.ico'
$manifest = Join-Path $PSScriptRoot 'Length.manifest'
$sources = @(
    (Join-Path $PSScriptRoot 'Length.cs')
    (Join-Path $PSScriptRoot 'BrightnessSlider.cs')
    (Join-Path $PSScriptRoot 'ScreenDimmer.cs')
    (Join-Path $PSScriptRoot 'MonitorBrightness.cs')
)

& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 "/out:$OutputPath" "/win32icon:$icon" "/win32manifest:$manifest" /reference:Accessibility.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll @sources
if ($LASTEXITCODE -ne 0) {
    throw "Length compilation failed with exit code $LASTEXITCODE."
}
Write-Output $OutputPath
