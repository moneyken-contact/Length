param(
    [string]$InnoCompiler = 'ISCC.exe'
)

$ErrorActionPreference = 'Stop'
$compiler = (Get-Command $InnoCompiler -CommandType Application).Source
$outputDirectory = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null

& (Join-Path $PSScriptRoot 'Build.ps1') -OutputPath (Join-Path $outputDirectory 'Length.exe')
& $compiler (Join-Path $PSScriptRoot 'Length.iss')
if ($LASTEXITCODE -ne 0) {
    throw "Installer compilation failed with exit code $LASTEXITCODE."
}
