[CmdletBinding()]
param(
    [string]$Models = 'D:\小项目\ByteDance\Rabbits\Assets\Arts\Modle\Heroes\Rabbit',
    [string]$Cdn = 'https://15000.top/game-updates/assets/com.novorizon.gamestarter.rabbittest/windows-x64/DefaultPackage/',
    [string]$Unity = 'C:\Program Files\Unity 2022.3.62f1\Editor\Unity.exe',
    [switch]$StageOnly,
    [switch]$BundlesOnly
)

$ErrorActionPreference = 'Stop'
$gameStarter = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$output = Join-Path $gameStarter 'Artifacts/YooAssetRabbit'
$project = Join-Path $output 'UnityProject'
$assets = Join-Path $project 'Assets'
$demo = Join-Path $assets 'RabbitTest'

function Copy-Tree([string]$Source, [string]$Destination) {
    & robocopy.exe $Source $Destination /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) {
        throw "Failed to copy $Source to $Destination (robocopy $LASTEXITCODE)."
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $project 'ProjectSettings/ProjectVersion.txt'))) {
    Copy-Tree (Join-Path $gameStarter 'Packages') (Join-Path $project 'Packages')
    Copy-Tree (Join-Path $gameStarter 'Library/PackageCache') (Join-Path $project 'Library/PackageCache')
    Copy-Tree (Join-Path $gameStarter 'ProjectSettings') (Join-Path $project 'ProjectSettings')
    Copy-Tree (Join-Path $gameStarter 'Assets/Settings/NovorizonURP') (Join-Path $assets 'Settings/NovorizonURP')
    Copy-Item -LiteralPath (Join-Path $gameStarter 'Assets/UniversalRenderPipelineGlobalSettings.asset') -Destination $assets
    Copy-Item -LiteralPath (Join-Path $gameStarter 'Assets/UniversalRenderPipelineGlobalSettings.asset.meta') -Destination $assets
    $fontDirectory = Join-Path $assets 'Resources/Bootstrap'
    New-Item -ItemType Directory -Force $fontDirectory | Out-Null
    foreach ($file in 'StartupFont.otf', 'StartupFont.otf.meta') {
        Copy-Item -LiteralPath (Join-Path $gameStarter "Assets/Resources/Bootstrap/$file") -Destination $fontDirectory
    }
}

New-Item -ItemType Directory -Force (Join-Path $demo 'Editor') | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RabbitDemo.cs') -Destination $demo -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Editor/RabbitBuild.cs') -Destination (Join-Path $demo 'Editor') -Force
foreach ($variant in 'Warrior', 'Mage') {
    $modelDirectory = Join-Path $demo "Source/$variant"
    foreach ($directory in 'Model', 'Textures', 'Materials', 'Animations') {
        New-Item -ItemType Directory -Force (Join-Path $modelDirectory $directory) | Out-Null
    }
    Copy-Tree (Join-Path $Models "$variant/Textures") (Join-Path $modelDirectory 'Textures')
    Copy-Tree (Join-Path $Models "$variant/Materials") (Join-Path $modelDirectory 'Materials')
    foreach ($asset in "Prefab_Rabbit_$variant.prefab", "Model/Character_Rabbit_$variant.fbx", "Animations/Animation_Rabbit_${variant}_Idle.anim") {
        Copy-Item -LiteralPath (Join-Path $Models "$variant/$asset"), (Join-Path $Models "$variant/$asset.meta") `
            -Destination (Join-Path $modelDirectory (Split-Path -Parent $asset)) -Force
    }
}

if ($StageOnly) {
    Write-Output $project
    exit 0
}

$arguments = "-batchmode -nographics -quit -buildTarget Win64 -projectPath `"$project`" -logFile `"$output/build.log`" " +
    "-executeMethod GameStarter.RabbitTest.RabbitBuild.Run -rabbit-output `"$output`" -rabbit-cdn `"$Cdn`""
if ($BundlesOnly) {
    $arguments += ' -rabbit-bundles-only yes'
}
$process = Start-Process -FilePath $Unity -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden
if ($process.ExitCode -ne 0) {
    throw "Unity exited with code $($process.ExitCode). See $output/build.log."
}
