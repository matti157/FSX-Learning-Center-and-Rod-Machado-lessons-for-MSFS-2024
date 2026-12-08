<#
.SYNOPSIS
  Builds the single file users download: publish\FsxLearningCenter.Setup.exe (and a zip with it, for flightsim.to).

.DESCRIPTION
  One exe holds everything: .NET 10, the setup, the installer's files (bridge, navaids, hoops, panel, charts) and the
  instructor. The user double-clicks it, the setup starts and installs everything.

  - The instructor is published first, self-contained with ASP.NET Core: the setup copies it alone into
    %LOCALAPPDATA%\FsxLearningCenter\app and MSFS 2024 starts it in the background, where a missing runtime would fail
    without any message.
  - The setup is then published as a single self-contained file that also bundles the instructor
    (IncludeAllContentForSelfExtract, compressed). At its first start it is extracted to
    %TEMP%\.net\FsxLearningCenter.Setup\<hash> (a few seconds), and AppContext.BaseDirectory points there.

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
$work = Join-Path $Output "work"
$instructor = Join-Path $work "instructor"
$exe = Join-Path $Output "FsxLearningCenter.Setup.exe"
$zip = Join-Path $Output "FsxLearningCenter-$version.zip"

# the packages compiled with the MSFS 2024 SDK must be there: the setup would install a mod without them
foreach ($file in "msfs\bridge\bin\RML_Bridge.spb", "msfs\panel\bin\RodMachadoLessons.spb", "msfs\navaids\bin\RML_Navaids.bgl",
                  "msfs\hoops\Packages\rodmachado-hoops\SimObjects\Misc\RML_Hoop\sim.cfg") {
    if (-not (Test-Path (Join-Path $root $file))) { throw "Missing ${file}: build it with the MSFS 2024 SDK (docs\DEVELOPMENT.md)." }
}

if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
New-Item -ItemType Directory -Path $Output | Out-Null

$common = @("-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:SatelliteResourceLanguages=en")
if ($MsfsSdkRoot) { $common += "-p:MsfsSdkRoot=$MsfsSdkRoot" }

Write-Host "1/2 Instructor (.NET 10 and ASP.NET Core included)..."
dotnet publish (Join-Path $root "src\RodMachado.Instructor") @common -o $instructor
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the instructor failed" }
foreach ($file in "FsxLearningCenter.Instructor.exe", "SimConnect.dll") {
    if (-not (Test-Path (Join-Path $instructor $file))) {
        throw "Missing $file in the instructor (SimConnect.dll: install the MSFS 2024 SDK or pass -MsfsSdkRoot)."
    }
}

Write-Host "2/2 Setup: one exe with everything inside..."
$setupOut = Join-Path $work "setup"
dotnet publish (Join-Path $root "src\RodMachado.Setup") @common -o $setupOut `
    -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    "-p:InstructorPublishDir=$instructor"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the setup failed" }

$extra = Get-ChildItem $setupOut | Where-Object { $_.Name -ne "FsxLearningCenter.Setup.exe" }
if ($extra) { throw "The setup is not a single file, there are also: $($extra.Name -join ', ')" }
Move-Item (Join-Path $setupOut "FsxLearningCenter.Setup.exe") $exe
Remove-Item $work -Recurse -Force

Compress-Archive -Path $exe -DestinationPath $zip -CompressionLevel Optimal
$size = [math]::Round((Get-Item $exe).Length / 1MB)
Write-Host "Done: $exe ($size MB) and $zip. Attach them to the GitHub release v$version."
