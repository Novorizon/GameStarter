param(
    [Parameter(Mandatory=$true)][string]$UnityEditor,
    [ValidateSet("ImportSamples", "Compile", "Editor", "TowerDefense", "StartupCycles", "LocalSource", "Player")][string]$Phase = "Editor",
    [string]$ProjectPath = (Split-Path $PSScriptRoot -Parent),
    [switch]$PhoneLayout
)
$ErrorActionPreference = "Stop"
$project = (Resolve-Path $ProjectPath).Path
if (!(Test-Path $UnityEditor)) { throw "Unity Editor executable was not found: $UnityEditor" }

function Assert-ValidationCheckoutClosed {
    if (Test-Path -LiteralPath (Join-Path $project "Temp/UnityLockfile")) {
        throw "Unity is open in $project. Use a separate, closed checkout for native validation."
    }
}

function Invoke-WithValidationEditor([scriptblock]$action) {
    Assert-ValidationCheckoutClosed
    $source = Join-Path $project "NativeFixtures~/Editor/NativeValidation"
    $destination = Join-Path $project "Assets/Scripts/Editor/NativeValidation"
    if ((Test-Path -LiteralPath $destination) -or (Test-Path -LiteralPath ($destination + ".meta"))) {
        throw "Validation Editor assets already exist: $destination. Check the validation checkout before retrying."
    }

    $staged = [System.Collections.Generic.List[string]]::new()
    $created = $false
    try {
        New-Item -ItemType Directory -Path $destination | Out-Null
        $created = $true
        foreach ($file in Get-ChildItem -LiteralPath $source -File) {
            $asset = Join-Path $destination $file.Name
            $staged.Add($asset)
            [System.IO.File]::Copy($file.FullName, $asset, $false)
        }
        [System.IO.File]::Copy(($source + ".meta"), ($destination + ".meta"), $false)
        $staged.Add($destination + ".meta")
        & $action
    }
    finally {
        if ($created) {
            if (Test-Path -LiteralPath (Join-Path $project "Temp/UnityLockfile")) {
                Write-Warning "The validation checkout is still locked. Clean up the staged Editor assets after Unity has closed."
            }
            else {
                foreach ($asset in $staged) {
                    if (Test-Path -LiteralPath $asset) { Remove-Item -LiteralPath $asset }
                }
                [System.IO.Directory]::Delete($destination)
            }
        }
    }
}

$report = Join-Path $project "Artifacts/NativeValidation"
New-Item -ItemType Directory -Force $report | Out-Null

function Invoke-Unity([string]$method, [string]$name, [bool]$quit, [string[]]$extraArguments = @()) {
    Remove-Item (Join-Path $report ($name + ".json")) -ErrorAction SilentlyContinue
    if ($name -eq "import-samples") { Remove-Item (Join-Path $report "imported-samples.txt") -ErrorAction SilentlyContinue }
    if ($name -eq "compile") { Remove-Item (Join-Path $report "sample-assemblies.json") -ErrorAction SilentlyContinue }
    $arguments = @("-batchmode", "-projectPath", "`"$project`"", "-buildTarget", "Win64", "-executeMethod", $method, "-logFile", "`"$(Join-Path $report ($name + '.log'))`"")
    if ($quit) { $arguments += "-quit" }
    if ($extraArguments.Count -gt 0) { $arguments += $extraArguments }
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Unity $name failed ($($process.ExitCode)); inspect $report" }
    if ($name -in @("compile", "editor")) {
        $result = Get-Content (Join-Path $report ($name + ".json")) -Raw | ConvertFrom-Json
        if (!$result.success) { throw "Unity $name did not report success" }
    }
    if ($name -eq "compile") {
        $samples = Get-Content (Join-Path $report "sample-assemblies.json") -Raw | ConvertFrom-Json
        if (!$samples.success -or $samples.sampleCount -eq 0 -or $samples.assemblies.Count -eq 0) {
            throw "Sample assembly verification did not report success"
        }
    }
    if ($name -eq "import-samples" -and !(Test-Path (Join-Path $report "imported-samples.txt"))) {
        throw "Sample import report is missing"
    }
}

Invoke-WithValidationEditor {
    switch ($Phase) {
        "ImportSamples" {
            Invoke-Unity "Game.Editor.SampleValidation.ImportSamples" "import-samples" $true
        }
        "Compile" {
            Invoke-Unity "Game.Editor.NativeValidation.CompileScripts" "compile" $true
        }
        "Editor" {
            Invoke-Unity "Game.Editor.NativeValidation.EditorSmoke" "editor" $false
        }
        "TowerDefense" {
            $layout = @()
            if ($PhoneLayout) { $layout += "--novorizon-phone-layout" }
            Invoke-Unity "Game.Editor.TowerDefenseValidation.Run" "tower-defense" $false $layout
        }
        "StartupCycles" {
            Invoke-Unity "Game.Editor.GameEntryValidation.Run" "startup-cycles" $false
        }
        "LocalSource" {
            Invoke-Unity "Game.Editor.NativeValidation.BuildLocalPlayer" "local-source" $true
        }
        "Player" {
            Invoke-Unity "Game.Editor.NativeValidation.BuildHybridPlayer" "player-build" $true
        }
    }
}
Write-Host "Native validation phase completed. Reports: $report"
