# Builds AirborneVikings.dll against YOUR copy of Valheim and puts it in the plugins folder.
param([string]$Valheim = "", [string]$BepInEx = "")
$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
function Stop-With($t) { Write-Host "`n$t" -ForegroundColor Red; exit 1 }

# 1. Find Valheim through the Steam libraries
if (-not $Valheim) {
    $steam = (Get-ItemProperty "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue).SteamPath
    $libs = @()
    if ($steam) {
        $libs += $steam
        $vdf = Join-Path $steam "steamapps\libraryfolders.vdf"
        if (Test-Path -LiteralPath $vdf) {
            foreach ($m in [regex]::Matches((Get-Content -LiteralPath $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $libs += $m.Groups[1].Value.Replace('\\', '\')
            }
        }
    }
    foreach ($l in $libs) {
        $p = Join-Path $l "steamapps\common\Valheim"
        if (Test-Path -LiteralPath (Join-Path $p "valheim_Data\Managed\assembly_valheim.dll")) { $Valheim = $p; break }
    }
}
if (-not $Valheim) { Stop-With 'Valheim was not found. Run: .\build.ps1 -Valheim "D:\...\Valheim"' }
$managed = Join-Path $Valheim "valheim_Data\Managed"
if (-not (Test-Path -LiteralPath (Join-Path $managed "assembly_valheim.dll"))) { Stop-With "No assembly_valheim.dll in $managed" }

# 2. Find a BepInEx folder that has Jotunn (r2modman, Thunderstore or installed by hand)
function Find-Jotunn($dir) {
    Get-ChildItem -LiteralPath (Join-Path $dir "plugins") -Recurse -Filter "Jotunn.dll" -ErrorAction SilentlyContinue | Select-Object -First 1
}
if ($BepInEx) { $candidates = @($BepInEx) }
else {
    $candidates = @(Join-Path $Valheim "BepInEx")
    foreach ($root in "$env:APPDATA\r2modmanPlus-local\Valheim\profiles", "$env:APPDATA\Thunderstore Mod Manager\DataFolder\Valheim\profiles") {
        if (Test-Path -LiteralPath $root) {
            Get-ChildItem -LiteralPath $root -Directory | ForEach-Object { $candidates += Join-Path $_.FullName "BepInEx" }
        }
    }
}
$found = @($candidates | Where-Object { (Test-Path -LiteralPath (Join-Path $_ "core\BepInEx.dll")) -and (Find-Jotunn $_) })
if ($found.Count -eq 0) { Stop-With "No BepInEx with Jotunn was found. Install Jotunn (and BepInExPack_Valheim) with r2modman and try again." }
if ($found.Count -gt 1) {
    Write-Host "Several profiles have Jotunn:"
    for ($i = 0; $i -lt $found.Count; $i++) { Write-Host "  [$i] $($found[$i])" }
    $BepInEx = $found[[int](Read-Host "Which one should the mod go into? (number)")]
} else { $BepInEx = $found[0] }
$jotunn = (Find-Jotunn $BepInEx).FullName

# 3. Find the C# compiler in the .NET SDK
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Stop-With "The .NET SDK is missing. Run: winget install Microsoft.DotNet.SDK.8" }
$sdk = @(dotnet --list-sdks) | Select-Object -Last 1
if ($sdk -notmatch '^(\S+) \[(.+)\]$') { Stop-With "The .NET SDK is missing. Run: winget install Microsoft.DotNet.SDK.8" }
$csc = Join-Path $Matches[2] (Join-Path $Matches[1] "Roslyn\bincore\csc.dll")

# 4. Build directly against the game's own libraries, without NuGet
$out = Join-Path $PSScriptRoot "AirborneVikings.dll"
$lines = @("-nologo", "-nostdlib+", "-target:library", "-optimize+", "-langversion:latest", "-nowarn:1701,1702", "-out:`"$out`"")
Get-ChildItem -LiteralPath $managed -Filter *.dll | ForEach-Object { $lines += "-r:`"$($_.FullName)`"" }
$lines += "-r:`"$(Join-Path $BepInEx 'core\BepInEx.dll')`""
$lines += "-r:`"$(Join-Path $BepInEx 'core\0Harmony.dll')`""
$lines += "-r:`"$jotunn`""
Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "src") -Filter *.cs | ForEach-Object { $lines += "`"$($_.FullName)`"" }
$rsp = Join-Path $PSScriptRoot "build.rsp"
[IO.File]::WriteAllLines($rsp, [string[]]$lines)
$ErrorActionPreference = "Continue"
dotnet $csc -noconfig "@$rsp" | Tee-Object -FilePath (Join-Path $PSScriptRoot "build-log.txt")
if ($LASTEXITCODE -ne 0) { Stop-With "The build failed. See build-log.txt." }

# 5. Install
$ErrorActionPreference = "Stop"
$target = Join-Path $BepInEx "plugins\AirborneVikings"
New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item -LiteralPath $out -Destination $target -Force
Write-Host "`nDone. AirborneVikings.dll is in $target" -ForegroundColor Green
