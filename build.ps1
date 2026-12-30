# Builds BetterCursors for SPT 5.0 and 4.1 from one codebase, packs the release zips in dist\<spt>\ and copies each build
# into its SPT folder.
#   .\build.ps1                          (both; SPT folders from spt-path.txt for 5.0 and spt41-path.txt for 4.1)
#   .\build.ps1 -Spt 4.1                 (only that one)
#   .\build.ps1 -Spt 5.0 -SPTPath D:\SPT
#   .\build.ps1 -NoInstall               (build + zip only)
# The SPT 5.0 game must have been started once, so BepInEx has made BepInEx\interop.
param(
    [ValidateSet('5.0', '4.1')] [string[]] $Spt = @('5.0', '4.1'),
    [string] $SPTPath,
    [switch] $NoInstall
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'BetterCursors\BetterCursors.csproj'
$cursors = Join-Path $root 'BetterCursors\cursors'
if ($SPTPath -and $Spt.Count -gt 1) { throw '-SPTPath is one version''s folder: say which with -Spt 5.0 or -Spt 4.1.' }

$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$pluginVersion = Select-String -Path (Join-Path $root 'BetterCursors\Plugin.cs') -Pattern 'Version = "(.+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value }
if ($pluginVersion -ne $version) {
    throw "Version mismatch: BetterCursors.csproj $version, Plugin.cs $pluginVersion."
}

# the SDK may be installed per-user, so it may not be on PATH
$userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
$machineDotnet = 'C:\Program Files\dotnet\dotnet.exe'
$dotnet = if (Test-Path $machineDotnet) { $machineDotnet } elseif (Test-Path $userDotnet) { $userDotnet } else { 'dotnet' }

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

foreach ($one in $Spt) {
    $pathName = if ($one -eq '5.0') { 'spt-path.txt' } else { 'spt41-path.txt' }
    $folder = $SPTPath
    if (-not $folder) {
        $pathFile = Join-Path $root $pathName
        if (-not (Test-Path $pathFile)) { throw "Put your SPT $one folder in $pathName, or pass -Spt $one -SPTPath." }
        $folder = (Get-Content $pathFile -Raw).Trim()
    }
    $isFive = Test-Path (Join-Path $folder 'BepInEx\core\BepInEx.Unity.IL2CPP.dll')
    if ($isFive -ne ($one -eq '5.0') -or -not (Test-Path (Join-Path $folder 'BepInEx\core'))) { throw "$folder isn't an SPT $one folder." }
    if ($isFive -and -not (Test-Path (Join-Path $folder 'BepInEx\interop\Assembly-CSharp.dll'))) {
        throw "$folder has no BepInEx\interop yet. Start the game once so BepInEx can make it."
    }

    & $dotnet build $project -c Release "-p:Spt=$one" "-p:SPTPath=$folder" --nologo
    if ($LASTEXITCODE -ne 0) { throw "The build for SPT $one failed." }
    $dll = Join-Path $root "BetterCursors\bin\$one\BetterCursors.dll"

    # laid out like the SPT folder, so the zip can be extracted straight over it
    $dist = Join-Path $root "dist\$one"
    $stage = Join-Path $dist "BetterCursors-$version"
    $plugins = Join-Path $stage 'BepInEx\plugins\BetterCursors'
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force $plugins | Out-Null
    Copy-Item $dll $plugins
    Copy-Item $cursors $plugins -Recurse
    Copy-Item (Join-Path $root 'LICENSE') $plugins

    $suffix = if ($one -eq '5.0') { '-spt5' } else { '' }
    $zip = Join-Path $dist "BetterCursors-$version$suffix.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    $archive = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        Get-ChildItem $stage -Recurse -File | ForEach-Object {
            $entry = $_.FullName.Substring($stage.Length + 1).Replace('\', '/')
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $entry) | Out-Null
        }
    }
    finally {
        $archive.Dispose()
    }
    Write-Host "Packed $zip"
    Write-Host "SHA-256 BetterCursors.dll (SPT $one): $((Get-FileHash $dll -Algorithm SHA256).Hash)"

    if (-not $NoInstall) {
        $dest = Join-Path $folder 'BepInEx\plugins\BetterCursors'
        New-Item -ItemType Directory -Force $dest | Out-Null
        Copy-Item $dll $dest -Force
        Copy-Item $cursors $dest -Recurse -Force
        Write-Host "Installed to $dest"
    }
}
