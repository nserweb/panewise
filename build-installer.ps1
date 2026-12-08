# Builds the Panewise installer: one self-contained file that needs no .NET on the target PC.
# Output: dist\Panewise-Setup-<version>.exe
#
#   .\build-installer.ps1

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'src\Panewise\Panewise.csproj'
[xml]$xml = Get-Content $project
$version = ($xml.Project.PropertyGroup | Where-Object { $_.InformationalVersion } | Select-Object -First 1).InformationalVersion

$publish = Join-Path $root 'dist\publish'
dotnet publish $project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:SatelliteResourceLanguages=en -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

$setup = Join-Path $root "dist\Panewise-Setup-$version.exe"
Copy-Item (Join-Path $publish 'Panewise.exe') $setup -Force
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash
"{0}  {1}" -f $hash, (Split-Path $setup -Leaf) | Set-Content (Join-Path $root "dist\Panewise-Setup-$version.sha256") -Encoding ascii
"Installer: $setup ({0:N1} MB)" -f ((Get-Item $setup).Length / 1MB)
"SHA-256:   $hash"
