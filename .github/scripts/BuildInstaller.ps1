param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,

    [Parameter(Mandatory)]
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$outputPath = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$devenv = & $vswhere -latest -products '*' -find 'Common7\IDE\devenv.com'
if ($LASTEXITCODE -ne 0 -or -not $devenv) { throw 'devenv.com not found via vswhere.' }

Push-Location -LiteralPath $repoRoot
try {
    # Keep the publish path in sync with the installer project's SourcePath.
    dotnet publish -c Release -r win-x64 -o CrossPlatformUI.Desktop/bin/Release/net10.0/publish/win-x64 CrossPlatformUI.Desktop/CrossPlatformUI.Desktop.csproj
    if ($LASTEXITCODE -ne 0) { throw "Desktop publish failed with exit code $LASTEXITCODE." }

    # The installer project's Publish Items use this profile for Z2R and the shared assets.
    dotnet publish -c Release -p:PublishProfile=Installer CommandLine/CommandLine.csproj
    if ($LASTEXITCODE -ne 0) { throw "Command-line publish failed with exit code $LASTEXITCODE." }

    # The installer is excluded from solution builds. Select its configuration explicitly.
    & $devenv Z2Randomizer.sln /build 'Release|x64' /project Z2RandomizerSetup /projectconfig Release
    if ($LASTEXITCODE -ne 0) { throw "Installer build failed with exit code $LASTEXITCODE." }

    $installer = Join-Path $outputPath "Z2Randomizer-$Version-Windows-Installer.msi"
    Copy-Item -LiteralPath 'Z2RandomizerSetup/Release/Z2RandomizerSetup.msi' -Destination $installer -Force
}
finally {
    Pop-Location
}

if ($env:GITHUB_OUTPUT) { "installer=$installer" >> $env:GITHUB_OUTPUT }
Write-Output $installer
