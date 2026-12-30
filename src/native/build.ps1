$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $framework)) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
Push-Location -LiteralPath $PSScriptRoot
try {
    $buildArgs = @('/nologo','/utf8output','/codepage:65001','/platform:anycpu','/optimize+','/reference:System.dll','/reference:System.Core.dll','/reference:System.Xml.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Web.Extensions.dll','InputState.cs','KeyboardHook.cs','KeyboardLibrary.cs','KeyboardSurface.cs','VectorAtlas.cs','WindowSurface.cs','BakedSurface.cs','TypingPaws.cs','BakedAmbient.cs','BakedLeds.cs','OverlayControls.cs','Nut65Pet.cs')
    $buildArgs += 'GalleryLink.cs'
    $gallery = @($buildArgs | Where-Object { $_ -notin @('KeyboardHook.cs','OverlayControls.cs','Nut65Pet.cs') })
    $gallery += @('/reference:System.Net.Http.dll','/reference:System.Security.dll','/reference:System.IO.Compression.dll')
    $gallery += @(Get-ChildItem -LiteralPath '..\gallery' -Filter '*.cs' -File | ForEach-Object { $_.FullName })
    $buildArgs += '/resource:paw-poses.png,Nut65Desk.PawPoses'
    $icon = @()
    if (Test-Path -LiteralPath 'keyboard.ico') { $icon += '/win32icon:keyboard.ico' }
    & $framework /target:winexe /out:KeycapPet.exe @icon @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "C# compiler returned $LASTEXITCODE" }
    & $framework /target:winexe /out:KeycapPet.Gallery.exe @icon @gallery
    if ($LASTEXITCODE -ne 0) { throw "Gallery compiler returned $LASTEXITCODE" }
}
finally { Pop-Location }
