param(
    [string]$OwmlDir,
    [string]$NomaiVrDir,
    [string]$GameManagedDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$manifest = Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
$project = Join-Path $root 'NomaiVRLyingDown.csproj'
if ($manifest.version -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$' -or
    $manifest.uniqueName -cne 'LyingDown.NomaiVR' -or
    $manifest.filename -cne 'NomaiVRLyingDown.dll' -or
    @($manifest.dependencies) -cnotcontains 'Raicuparta.NomaiVR') {
    throw 'Check the version, mod ID, filename and NomaiVR dependency in manifest.json.'
}
if (Select-String -LiteralPath $project -Pattern "<Version>$([regex]::Escape($manifest.version))</Version>" -Quiet) {
    $buildArgs = @($project, '-c', 'Release', '--nologo', '-warnaserror')
} else {
    throw 'The project version must match manifest.json.'
}
if ($OwmlDir) { $buildArgs += "-p:OwmlDir=$OwmlDir" }
if ($NomaiVrDir) { $buildArgs += "-p:NomaiVrDir=$NomaiVrDir" }
if ($GameManagedDir) { $buildArgs += "-p:GameManagedDir=$GameManagedDir" }
dotnet build @buildArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$output = Join-Path $root 'dist'
[void](New-Item -ItemType Directory -Path $output -Force)
$zipPath = Join-Path $output "$($manifest.uniqueName).zip"
$build = Join-Path $root 'bin/Release/net48'
$files = @(
    (Join-Path $build $manifest.filename)
    (Join-Path $build 'manifest.json')
    (Join-Path $build 'default-config.json')
    (Join-Path $root 'LICENSE')
)
$stream = [IO.File]::Create($zipPath)
try {
    $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($file in $files) {
            $entry = "$($manifest.uniqueName)/$([IO.Path]::GetFileName($file))"
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file, $entry)
        }
    } finally {
        $archive.Dispose()
    }
} finally {
    $stream.Dispose()
}
Write-Output "Created $zipPath"
