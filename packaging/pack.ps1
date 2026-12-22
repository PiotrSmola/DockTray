<#
.SYNOPSIS
Buduje DockTray i pakuje go Velopackiem: Setup.exe (Windows), AppImage (Linux) albo .pkg (macOS).

.EXAMPLE
dotnet tool install -g vpk --version 1.2.161
./packaging/pack.ps1 -Rid win-x64 -Version 0.1.0
#>
param(
    [Parameter(Mandatory)][ValidateSet('win-x64', 'win-arm64', 'linux-x64', 'osx-arm64')][string] $Rid,
    [Parameter(Mandatory)][string] $Version,
    [string] $Output = 'Releases',
    # Pakuje to, co już leży w publish/<rid>.
    [switch] $SkipPublish
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location (Split-Path $PSScriptRoot)

$publish = "publish/$Rid"
$isWindowsApp = $Rid.StartsWith('win')

if (-not $SkipPublish) {
    if ($isWindowsApp) {
        $platform = $Rid -eq 'win-arm64' ? 'ARM64' : 'x64'
        dotnet publish src/DockTray.App -c Release -r $Rid -p:Platform=$platform -p:Version=$Version -o $publish
    }
    else {
        dotnet publish src/DockTray.Desktop -c Release -r $Rid -p:Version=$Version -o $publish
    }
}

# Kanał trafia do nazw plików i decyduje, które wydania widzi zainstalowana aplikacja.
$channel = @{ 'win-x64' = 'win'; 'win-arm64' = 'win-arm64'; 'linux-x64' = 'linux'; 'osx-arm64' = 'osx' }[$Rid]
$options = @(
    '--packId', 'DockTray', '--packTitle', 'DockTray', '--packAuthors', 'Piotr Smoła',
    '--packVersion', $Version, '--packDir', $publish, '--runtime', $Rid, '--channel', $channel, '--outputDir', $Output,
    '--exclude', '.*\.(pdb|dbg|dsym|dwarf)($|/.*)'
)

if ($isWindowsApp) {
    $options += '--mainExe', 'DockTray.exe', '--icon', 'src/DockTray.App/Assets/DockTray.ico', '--shortcuts', 'StartMenuRoot'
}
elseif ($Rid -eq 'linux-x64') {
    $options += '--mainExe', 'DockTray', '--icon', 'src/DockTray.Desktop/Assets/DockTray.png', '--categories', 'Development;Utility'
}
else {
    # LSUIElement ukrywa aplikację w Docku, a tego nie da się ustawić opcją vpk.
    $plist = Join-Path ([IO.Path]::GetTempPath()) 'DockTray-Info.plist'
    (Get-Content packaging/Info.plist -Raw).Replace('@VERSION@', $Version.Split('-')[0]) | Set-Content $plist
    $options += '--mainExe', 'DockTray', '--icon', 'packaging/DockTray.icns', '--plist', $plist

    # --exclude nie obejmuje folderów, a symbole są większe niż sam program.
    Remove-Item "$publish/*.dSYM" -Recurse -Force
}

vpk pack @options
