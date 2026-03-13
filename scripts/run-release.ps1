param(
    [switch]$SkipTests,
    [switch]$ForceRebuild,
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$distDir = Join-Path $root 'dist'
$scriptsDir = Join-Path $root 'scripts'
$srcDir = Join-Path $root 'src'
$stampPath = Join-Path $distDir 'release-runner-stamp.json'
$releaseScript = Join-Path $scriptsDir 'release.ps1'
$defaultArtifact = Join-Path $distDir 'mlss-studio-win-x64.exe'
$artifactPattern = 'mlss-studio-win-x64*.exe'

function Get-InputFiles {
    $roots = @($srcDir, $scriptsDir)
    $files = New-Object System.Collections.Generic.List[string]

    foreach ($path in $roots) {
        if (-not (Test-Path $path)) {
            continue
        }

        Get-ChildItem -Path $path -File -Recurse | Where-Object {
            $_.FullName -notmatch '\\(bin|obj|publish|dist)\\'
        } | ForEach-Object {
            $files.Add($_.FullName)
        }
    }

    foreach ($rootFile in @('NuGet.Config', 'global.json', 'Directory.Build.props', 'Directory.Build.targets')) {
        $candidate = Join-Path $root $rootFile
        if (Test-Path $candidate) {
            $files.Add($candidate)
        }
    }

    $files | Sort-Object -Unique
}

function Get-RelativePath {
    param([Parameter(Mandatory = $true)][string]$FullPath)

    $rootPath = [System.IO.Path]::GetFullPath($root)
    if (-not $rootPath.EndsWith('\')) {
        $rootPath += '\'
    }

    $rootUri = [System.Uri]::new($rootPath)
    $fileUri = [System.Uri]::new([System.IO.Path]::GetFullPath($FullPath))
    return [System.Uri]::UnescapeDataString($rootUri.MakeRelativeUri($fileUri).ToString())
}

function Get-ProjectFingerprint {
    $builder = New-Object System.Text.StringBuilder
    foreach ($file in Get-InputFiles) {
        $relative = Get-RelativePath -FullPath $file
        $hash = (Get-FileHash -Path $file -Algorithm SHA256).Hash.ToLowerInvariant()
        [void]$builder.AppendLine("$relative|$hash")
    }

    $manifestBytes = [System.Text.Encoding]::UTF8.GetBytes($builder.ToString())
    $stream = [System.IO.MemoryStream]::new($manifestBytes)
    try {
        return (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    finally {
        $stream.Dispose()
    }
}

function Get-LatestArtifact {
    if (-not (Test-Path $distDir)) {
        return $null
    }

    return Get-ChildItem -Path $distDir -Filter $artifactPattern -File |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1
}

function Read-Stamp {
    if (-not (Test-Path $stampPath)) {
        return $null
    }

    try {
        return Get-Content -Path $stampPath -Raw | ConvertFrom-Json
    }
    catch {
        return $null
    }
}

function Write-Stamp {
    param(
        [Parameter(Mandatory = $true)][string]$Fingerprint,
        [Parameter(Mandatory = $true)][string]$ArtifactPath
    )

    if (-not (Test-Path $distDir)) {
        New-Item -ItemType Directory -Force -Path $distDir | Out-Null
    }

    [pscustomobject]@{
        Fingerprint  = $Fingerprint
        ArtifactPath = $ArtifactPath
        GeneratedUtc = [DateTime]::UtcNow.ToString('o')
    } | ConvertTo-Json | Set-Content -Path $stampPath -Encoding UTF8
}

if (-not (Test-Path $releaseScript)) {
    throw "Missing release script: $releaseScript"
}

$currentFingerprint = Get-ProjectFingerprint
$stamp = Read-Stamp
$artifact = $null

if ($stamp -and $stamp.ArtifactPath -and (Test-Path $stamp.ArtifactPath)) {
    $artifact = Get-Item $stamp.ArtifactPath
}
elseif (Test-Path $defaultArtifact) {
    $artifact = Get-Item $defaultArtifact
}
else {
    $artifact = Get-LatestArtifact
}

$needsBuild = $ForceRebuild -or
    -not $stamp -or
    $stamp.Fingerprint -ne $currentFingerprint -or
    -not $artifact

if ($needsBuild) {
    Write-Host 'Release inputs changed or artifact is missing. Building release...'
    if ($SkipTests) {
        & $releaseScript -SkipTests
    }
    else {
        & $releaseScript
    }

    if ($LASTEXITCODE -ne 0) {
        throw "Release build failed with exit code $LASTEXITCODE."
    }

    if (Test-Path $defaultArtifact) {
        $artifact = Get-Item $defaultArtifact
    }
    else {
        $artifact = Get-LatestArtifact
    }

    if (-not $artifact) {
        throw 'Release build completed, but no release artifact was found in dist.'
    }

    Write-Stamp -Fingerprint $currentFingerprint -ArtifactPath $artifact.FullName
}
else {
    Write-Host "No source changes detected. Reusing existing release artifact: $($artifact.FullName)"
}

if (-not $NoLaunch) {
    Write-Host "Launching: $($artifact.FullName)"
    Start-Process -FilePath $artifact.FullName | Out-Null
}
