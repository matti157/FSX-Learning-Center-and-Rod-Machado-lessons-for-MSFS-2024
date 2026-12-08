<#
.SYNOPSIS
  Builds the package users download: publish\FsxLearningCenter (setup + instructor) and its zip.

.DESCRIPTION
  .NET is included (self-contained, win-x64): the user installs nothing. The setup runs on its own copy of the .NET 10
  desktop runtime; the instructor, in the "instructor" folder, has its own copy with ASP.NET Core too, because the setup
  copies it alone into %LOCALAPPDATA%\FsxLearningCenter\app and MSFS 2024 starts it in the background, where a missing
  runtime would fail without any message.

  Needs the MSFS 2024 SDK for SimConnect.dll (or -MsfsSdkRoot) and the packages compiled once with the SDK
  (msfs\bridge\bin, msfs\panel\bin, msfs\navaids\bin, msfs\hoops\Packages): the script stops if one is missing.

.EXAMPLE
  pwsh tools\publish.ps1
  pwsh tools\publish.ps1 -MsfsSdkRoot "D:\MSFS 2024 SDK\"
#>
param(
    [string]$MsfsSdkRoot = "",
    [string]$Output = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Output) { $Output = Join-Path $root "publish" }

[xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
$version = $props.Project.PropertyGroup.Version
$package = Join-Path $Output "FsxLearningCenter"
$zip = Join-Path $Output "FsxLearningCenter-$version.zip"

# the packages compiled with the MSFS 2024 SDK must be there: the setup would install a mod without them
foreach ($file in "msfs\bridge\bin\RML_Bridge.spb", "msfs\panel\bin\RodMachadoLessons.spb", "msfs\navaids\bin\RML_Navaids.bgl",
                  "msfs\hoops\Packages\rodmachado-hoops\SimObjects\Misc\RML_Hoop\sim.cfg") {
    if (-not (Test-Path (Join-Path $root $file))) { throw "Missing ${file}: build it with the MSFS 2024 SDK (docs\DEVELOPMENT.md)." }
}

if (Test-Path $package) { Remove-Item $package -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

$common = @("-c", "Release", "-r", "win-x64", "--self-contained", "true",
            "-p:DebugType=none", "-p:SatelliteResourceLanguages=en")
if ($MsfsSdkRoot) { $common += "-p:MsfsSdkRoot=$MsfsSdkRoot" }

Write-Host "Publishing the instructor (.NET 10 + ASP.NET Core included)..."
dotnet publish (Join-Path $root "src\RodMachado.Instructor") @common -o (Join-Path $package "instructor")
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the instructor failed" }

Write-Host "Publishing the setup (.NET 10 desktop runtime included)..."
dotnet publish (Join-Path $root "src\RodMachado.Setup") @common -o $package
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the setup failed" }

# symbols are of no use to users (libSkiaSharp.pdb alone is about 100 MB)
Get-ChildItem $package -Recurse -Include *.pdb | Remove-Item -Force

if (-not (Test-Path (Join-Path $package "instructor\SimConnect.dll"))) {
    throw "SimConnect.dll is not in the instructor: install the MSFS 2024 SDK or pass -MsfsSdkRoot."
}
foreach ($exe in "FsxLearningCenter.Setup.exe", "instructor\FsxLearningCenter.Instructor.exe") {
    if (-not (Test-Path (Join-Path $package $exe))) { throw "Missing $exe in the package" }
}

Compress-Archive -Path $package -DestinationPath $zip -CompressionLevel Optimal
$size = [math]::Round((Get-Item $zip).Length / 1MB)
Write-Host "Done: $zip ($size MB). Attach it to the GitHub release v$version."
