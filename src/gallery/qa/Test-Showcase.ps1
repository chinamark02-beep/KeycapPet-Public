# Tests the gallery against an extracted Lite payload with an offline HTTP handler and no desktop IPC.
param([Parameter(Mandatory=$true)][string]$Payload,
      [string]$Shots = '',[string]$Catalog = '',
      [string]$SourceRoot = '')
if (!$SourceRoot) { $SourceRoot = Join-Path $PSScriptRoot '..\..' }
$Payload = (Resolve-Path -LiteralPath $Payload).ProviderPath
if ($Catalog) { $Catalog = (Resolve-Path -LiteralPath $Catalog).ProviderPath }
else { $Catalog = '-' }
$ErrorActionPreference = 'Stop'
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).ProviderPath
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$options = @(
    '/nologo', '/utf8output', '/codepage:65001', '/platform:anycpu', '/target:exe',
    '/main:Nut65Desk.ShowcaseTests',
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Xml.dll',
    '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
    '/reference:System.Web.Extensions.dll', '/reference:System.Net.Http.dll',
    '/reference:System.Security.dll', '/reference:System.IO.Compression.dll'
)
$native = @(
    'InputState', 'KeyboardLibrary', 'KeyboardSurface', 'VectorAtlas', 'WindowSurface',
    'BakedSurface', 'TypingPaws', 'BakedAmbient', 'BakedLeds'
)
$files = @($native | ForEach-Object { Join-Path $SourceRoot "native\$_.cs" })
$files += Get-ChildItem -LiteralPath (Join-Path $SourceRoot gallery) -Filter '*.cs' -File |
    ForEach-Object { $_.FullName }
$files += Join-Path $PSScriptRoot 'ShowcaseTests.cs'

$temp = [System.IO.Path]::GetTempPath()
$path = Join-Path $temp ('KeycapPet-Test-' + [Guid]::NewGuid().ToString('N'))
$scratch = New-Item -ItemType Directory -Path $path
try {
    $test = Join-Path $path 'ShowcaseTests.exe'
    & $compiler "/out:$test" @options @files
    if ($LASTEXITCODE -ne 0) { throw "Compiler returned $LASTEXITCODE" }
    foreach ($mode in @('normal', 'system')) {
        $capture = '-'
        if ($Shots) {
            $capture = (New-Item -ItemType Directory -Force -Path (Join-Path $Shots $mode)).FullName
        }
        & $test $Payload (Join-Path $path $mode) $capture $Catalog $mode
        if ($LASTEXITCODE -ne 0) { throw "Showcase tests returned $LASTEXITCODE" }
    }
}
finally {
    $actual = Get-Item -LiteralPath $path
    if ($actual.FullName -eq $scratch.FullName -and $actual.FullName -eq $path -and
        -not ($actual.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $actual.FullName -Recurse -Force
    }
}
