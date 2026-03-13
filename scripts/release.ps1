param(
    [switch]$SkipTests,
    [switch]$SkipSmokeTest
)

$ErrorActionPreference = 'Stop'

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$solution = Join-Path $root 'MlssStudio.sln'
$appProject = Join-Path $root 'src\MlssStudio.App\MlssStudio.App.csproj'
$testsProject = Join-Path $root 'tests\MlssStudio.Tests\MlssStudio.Tests.csproj'
$nugetConfig = Join-Path $root 'NuGet.Config'
$cliHome = Join-Path $root '.dotnet_cli_home'
$fallbackNugetPackages = Join-Path $root '.nuget\packages'
$userNugetPackages = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget\packages'
$nugetPackages = if (Test-Path $userNugetPackages) { $userNugetPackages } else { $fallbackNugetPackages }
$publishDir = Join-Path $root 'publish\win-x64'
$distDir = Join-Path $root 'dist'
$artifactPath = Join-Path $distDir 'mlss-studio-win-x64.exe'
$zipPath = Join-Path $distDir 'mlss-studio-win-x64.zip'
$checksumPath = Join-Path $distDir 'SHA256SUMS.txt'
$readmePath = Join-Path $distDir 'README.txt'
$xamlPath = Join-Path $root 'src\MlssStudio.App\MainWindow.axaml'

function Run-Dotnet {
    param([string[]]$Arguments)

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet command failed: dotnet $($Arguments -join ' ')"
    }
}

function Assert-UiContract {
    $requiredTokens = @(
        'Header="New Project..."',
        'Header="Open Project..."',
        'Header="View Map Data..."',
        'Click="ViewMapDataMenuItem_Click"',
        'ToolTip.Tip="Collision overlay (read-only)"',
        'LucideTriangleAlert',
        'LucideCheck'
    )

    foreach ($token in $requiredTokens) {
        if (-not (Select-String -Path $xamlPath -SimpleMatch -Pattern $token)) {
            throw "Missing required UI token: $token"
        }
    }

    $forbiddenTokens = @('ToolTip.Tip="Objects"', 'ToolTip.Tip="Eraser"', 'ToolTip.Tip="Flood Fill"', '&#x26A0;', '&#x2713;')
    foreach ($token in $forbiddenTokens) {
        if (Select-String -Path $xamlPath -SimpleMatch -Pattern $token) {
            throw "Hidden or glyph-based UI token is still present: $token"
        }
    }
}

New-Item -ItemType Directory -Force -Path $cliHome,$nugetPackages,$distDir | Out-Null
$env:DOTNET_CLI_HOME = $cliHome
$env:NUGET_PACKAGES = $nugetPackages

Assert-UiContract
Run-Dotnet @('restore', $solution, '--configfile', $nugetConfig, '-p:Configuration=Release', '-m:1')
Run-Dotnet @('list', $solution, 'package', '--vulnerable', '--include-transitive')
Run-Dotnet @('build', $solution, '-c', 'Release', '--no-restore', '-m:1')

if (-not $SkipTests) {
    Run-Dotnet @('test', $testsProject, '-c', 'Release', '--no-build', '-m:1')
}

if (Test-Path $publishDir) {
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}

Run-Dotnet @(
    'publish', $appProject,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '--no-restore',
    '-o', $publishDir
)

$publishedExe = Join-Path $publishDir 'MlssStudio.App.exe'
if (-not (Test-Path $publishedExe)) {
    throw "Published executable not found: $publishedExe"
}

if (-not $SkipSmokeTest) {
    $smokeErrorPath = Join-Path $publishDir 'startup-smoke.stderr.log'
    $smokeProcess = $null
    try {
        $smokeProcess = Start-Process `
            -FilePath $publishedExe `
            -WorkingDirectory $publishDir `
            -RedirectStandardError $smokeErrorPath `
            -PassThru
        $smokeDeadline = [DateTime]::UtcNow.AddSeconds(20)
        do {
            Start-Sleep -Milliseconds 250
            $smokeProcess.Refresh()
        } while (-not $smokeProcess.HasExited -and
                 $smokeProcess.MainWindowHandle -eq 0 -and
                 [DateTime]::UtcNow -lt $smokeDeadline)

        if ($smokeProcess.HasExited) {
            $smokeError = if (Test-Path $smokeErrorPath) { Get-Content -Raw -LiteralPath $smokeErrorPath } else { '' }
            throw "Published application exited before creating its main window. $smokeError"
        }

        if ($smokeProcess.MainWindowHandle -eq 0) {
            throw 'Published application remained alive but did not create a visible main window within 20 seconds.'
        }
    }
    finally {
        if ($smokeProcess -and -not $smokeProcess.HasExited) {
            Stop-Process -Id $smokeProcess.Id -Force
        }
        Remove-Item -LiteralPath $smokeErrorPath -Force -ErrorAction SilentlyContinue
    }
}

Copy-Item -LiteralPath $publishedExe -Destination $artifactPath -Force

$readme = @(
    'MLSS Studio 0.1.0-beta',
    '',
    '1. Run mlss-studio-win-x64.exe.',
    '2. Create a project with your legally obtained A88E ROM.',
    '3. All edits are written only to the project working ROM.',
    '',
    'No ROM or save state is included. mGBA/GDB integration is experimental.'
)
$readme | Set-Content -LiteralPath $readmePath -Encoding ASCII

$forbidden = Get-ChildItem -Path $publishDir,$distDir -File -Recurse | Where-Object {
    $_.Extension -eq '.gba' -or $_.Name -match '\.ss\d+$' -or $_.Name -eq 'mgba-cmd.txt'
}
if ($forbidden) {
    throw "Protected game data found in release output: $($forbidden.FullName -join ', ')"
}

$packageFiles = @(
    $artifactPath,
    $readmePath,
    (Join-Path $root 'LICENSE'),
    (Join-Path $root 'THIRD_PARTY_NOTICES.md'),
    (Join-Path $root 'CHANGELOG.md')
)
if (Test-Path $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
Compress-Archive -Path $packageFiles -DestinationPath $zipPath -CompressionLevel Optimal

$hashLines = foreach ($file in @($artifactPath, $zipPath)) {
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $file)"
}
$hashLines | Set-Content -LiteralPath $checksumPath -Encoding ASCII

Write-Host "Release package generated: $zipPath"
