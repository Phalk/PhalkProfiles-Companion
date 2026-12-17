param([string]$Output = 'bin\PhalkProfiles-Companion.exe')
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$toolsDir = Join-Path $PSScriptRoot '.buildtools'
New-Item -ItemType Directory -Force -Path $toolsDir, (Join-Path $PSScriptRoot 'bin') | Out-Null
function Get-Package([string]$name, [string]$version, [string]$marker) {
    $destination = Join-Path $toolsDir "$name.$version"
    if (-not (Test-Path -LiteralPath (Join-Path $destination $marker))) {
        $zip = Join-Path $toolsDir "$name.$version.zip"
        Invoke-WebRequest -UseBasicParsing "https://www.nuget.org/api/v2/package/$name/$version" -OutFile $zip
        Expand-Archive -LiteralPath $zip -DestinationPath $destination -Force
        Remove-Item -LiteralPath $zip
    }
    return $destination
}
$compiler = Get-Package 'Microsoft.Net.Compilers.Toolset' '4.14.0' 'tasks\net472\csc.exe'
$json = Get-Package 'Newtonsoft.Json' '13.0.4' 'lib\net45\Newtonsoft.Json.dll'
$jsonDll = Join-Path $json 'lib\net45\Newtonsoft.Json.dll'
$yaml = Get-Package 'YamlDotNet' '13.7.1' 'lib\net47\YamlDotNet.dll'
$yamlDll = Join-Path $yaml 'lib\net47\YamlDotNet.dll'
$outPath = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot $Output))
$outDir = [System.IO.Path]::GetDirectoryName($outPath)
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$sources = @('Program.cs', 'AutomaticBackupTracker.cs', 'GameProcessMatcher.cs', 'SteamLocal.cs', 'SteamLive.cs', 'SteamAchievements.cs', 'GogAchievements.cs', 'LocalAchievements.cs', 'LocalAchievementMonitor.cs', 'AchievementOverlay.cs', 'LocalAchievementDiscovery.cs', 'LocalAchievementsWindow.cs', 'BackupDestinationView.cs', 'OtherLibraries.cs', 'ManualGames.cs', 'SaveManager.cs', 'SavesWindow.cs', 'RestoreMappingDialog.cs', 'MainWindow.cs', 'CloudUsageView.cs', 'Localization.cs')
$sources += @(Get-ChildItem -LiteralPath 'CloudSaves' -Filter '*.cs' | ForEach-Object { $_.FullName })
& (Join-Path $compiler 'tasks\net472\csc.exe') /nologo /target:winexe /win32icon:icon.ico "/out:$outPath" '/resource:achievement.wav,PhalkProfiles.Achievement.wav' '/reference:System.Windows.Forms.dll' '/reference:System.Drawing.dll' '/reference:System.Web.Extensions.dll' '/reference:System.Security.dll' '/reference:System.IO.Compression.dll' '/reference:System.IO.Compression.FileSystem.dll' "/reference:$jsonDll" "/reference:$yamlDll" "/resource:$yamlDll,PhalkProfiles.Dependencies.YamlDotNet.dll" "/resource:$yaml\LICENSE.txt,PhalkProfiles.Dependencies.YamlDotNet.LICENSE.txt" "/resource:$jsonDll,PhalkProfiles.Dependencies.Newtonsoft.Json.dll" "/resource:$json\LICENSE.md,PhalkProfiles.Dependencies.Newtonsoft.Json.LICENSE.txt" $sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
