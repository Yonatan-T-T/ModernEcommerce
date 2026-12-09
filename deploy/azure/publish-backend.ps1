# Builds the API into a zip ready for Azure App Service (Windows, Free F1 plan).
#
#   powershell -ExecutionPolicy Bypass -File deploy\azure\publish-backend.ps1             (32-bit)
#   powershell -ExecutionPolicy Bypass -File deploy\azure\publish-backend.ps1 -Runtime win-x64   (64-bit)
#
# Output: deploy\out\backend.zip
#
# - Self-contained: the .NET runtime ships inside the zip, so it doesn't matter which .NET
#   versions the App Service offers.
# - The build must match the app's Configuration → General settings → Platform setting:
#   32 Bit → win-x86 (default), 64 Bit → win-x64. A mismatch gives "HTTP Error 500.32 - ANCM Failed to Load dll".
# - appsettings.Development.json is left out: it can hold local secrets (e.g. your AI key).

param(
    [ValidateSet('win-x86', 'win-x64')]
    [string]$Runtime = 'win-x86'
)

$ErrorActionPreference = 'Stop'

$repoRoot   = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$project    = Join-Path $repoRoot 'backend\src\LuminaBeauty.API\LuminaBeauty.API.csproj'
$outRoot    = Join-Path $repoRoot 'deploy\out'
$publishDir = Join-Path $outRoot 'backend'
$zipPath    = Join-Path $outRoot 'backend.zip'

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
if (Test-Path $zipPath)    { Remove-Item $zipPath -Force }
New-Item -ItemType Directory -Force $outRoot | Out-Null

Write-Host "Publishing API (Release, $Runtime, self-contained)..."
dotnet publish $project -c Release -r $Runtime --self-contained true -o $publishDir -p:PublishReadyToRun=false
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

# Never ship local-only files.
Get-ChildItem $publishDir -Filter 'appsettings.Development.json' -Recurse | Remove-Item -Force
Get-ChildItem $publishDir -Include '*.db', '*.db-shm', '*.db-wal' -Recurse | Remove-Item -Force

Write-Host "Creating $zipPath ..."
Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath $zipPath

$sizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
Write-Host "Done: $zipPath ($sizeMb MB)"
