<#
.SYNOPSIS
  Builds the single file users download: publish\FsxLearningCenter.Setup.exe (and a zip with it, for flightsim.to).

.DESCRIPTION
  One exe holds everything: .NET 10, the setup, the installer's files (wwwroot, bridge, navaids, hoops, panel, charts)
  and the instructor. The user double-clicks it, the setup starts and installs everything.

  1. The instructor is published self-contained, with ASP.NET Core (the setup copies it alone into
     %LOCALAPPDATA%\FsxLearningCenter\app and MSFS 2024 starts it in the background, where a missing runtime would fail
     without any message), and zipped: instructor.zip.
  2. The setup is built normally and its file folders are zipped: files.zip.
  3. The setup is published as a single self-contained file with the two zips embedded (PayloadDir, see Payload.cs):
     it starts from memory, unpacks files.zip into %TEMP%\FsxLearningCenter.Setup\<version> (a few MB) and
     instructor.zip straight into the app folder during the installation. Zips, not files of the single-file bundle:
     the bundler leaves out hostfxr.dll and hostpolicy.dll wherever they are, and the instructor needs them.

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

Add-Type -AssemblyName System.IO.Compression.FileSystem
$payload = Join-Path $work "payload"
New-Item -ItemType Directory -Path $payload -Force | Out-Null

Write-Host "1/3 Instructor (.NET 10 and ASP.NET Core included)..."
dotnet publish (Join-Path $root "src\RodMachado.Instructor") @common -o $instructor
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the instructor failed" }
foreach ($file in "FsxLearningCenter.Instructor.exe", "SimConnect.dll", "hostfxr.dll") {
    if (-not (Test-Path (Join-Path $instructor $file))) {
        throw "Missing $file in the instructor (SimConnect.dll: install the MSFS 2024 SDK or pass -MsfsSdkRoot)."
    }
}
[System.IO.Compression.ZipFile]::CreateFromDirectory($instructor, (Join-Path $payload "instructor.zip"),
    [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "2/3 Files of the setup..."
$setupBuild = Join-Path $work "setupbuild"
dotnet build (Join-Path $root "src\RodMachado.Setup") -c Release -o $setupBuild
if ($LASTEXITCODE -ne 0) { throw "dotnet build of the setup failed" }
$files = Join-Path $work "files"
New-Item -ItemType Directory -Path $files -Force | Out-Null
foreach ($folder in "wwwroot", "bridge", "navaids", "hoops", "panel", "charts") {
    if (-not (Test-Path (Join-Path $setupBuild $folder))) { throw "Missing $folder in the setup build" }
    Copy-Item (Join-Path $setupBuild $folder) $files -Recurse
}
[System.IO.Compression.ZipFile]::CreateFromDirectory($files, (Join-Path $payload "files.zip"),
    [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "3/3 Setup: one exe with everything inside..."
$setupOut = Join-Path $work "setup"
dotnet publish (Join-Path $root "src\RodMachado.Setup") @common -o $setupOut `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true "-p:PayloadDir=$payload"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the setup failed" }

$extra = Get-ChildItem $setupOut | Where-Object { $_.Name -ne "FsxLearningCenter.Setup.exe" }
if ($extra) { throw "The setup is not a single file, there are also: $($extra.Name -join ', ')" }
Move-Item (Join-Path $setupOut "FsxLearningCenter.Setup.exe") $exe
Remove-Item $work -Recurse -Force

Compress-Archive -Path $exe -DestinationPath $zip -CompressionLevel Optimal
$size = [math]::Round((Get-Item $exe).Length / 1MB)
Write-Host "Done: $exe ($size MB) and $zip. Attach them to the GitHub release v$version."
