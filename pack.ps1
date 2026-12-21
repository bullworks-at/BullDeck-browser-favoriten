# Baut Browser-Favoriten und verpackt es als BrowserFavoriten-<Version>.streamDeckPlugin (Windows, PowerShell)
$ErrorActionPreference = 'Stop'
$id  = 'com.github.bullworks-at.browserfavoriten'
$out = Join-Path $PSScriptRoot 'out'
$dir = Join-Path $out "$id.sdPlugin"
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish (Join-Path $PSScriptRoot 'BrowserFavoriten.csproj') -c Release -o $dir
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish fehlgeschlagen' }
Get-ChildItem $dir -Filter *.pdb | Remove-Item
$manifest = Join-Path $dir 'manifest.json'
if (-not (Test-Path $manifest)) { throw 'manifest.json fehlt im Ergebnis' }
# Version aus dem Manifest, ohne die vierte Stelle (1.0.0.0 -> 1.0.0)
$ver = ((Get-Content $manifest -Raw | ConvertFrom-Json).Version -split '\.')[0..2] -join '.'
$zip = Join-Path $out "$id.zip"
Compress-Archive -Path $dir -DestinationPath $zip
$pkg = Join-Path $out "BrowserFavoriten-$ver.streamDeckPlugin"
Move-Item $zip $pkg
Write-Host "Fertig: $pkg"
