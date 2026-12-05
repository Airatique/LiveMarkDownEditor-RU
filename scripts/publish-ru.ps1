<#
.SYNOPSIS
    Собирает переносимый архив русского редактора для Windows x64.
#>
[CmdletBinding()]
param(
    [string] $Destination = (Join-Path $PSScriptRoot '..\artifacts'),
    [string] $DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repository = Split-Path -Parent $PSScriptRoot
$output = [IO.Directory]::CreateDirectory($Destination).FullName
$archive = Join-Path $output 'LiveMarkDownEditor-RU-win-x64.zip'
if (Test-Path -LiteralPath $archive) {
    throw "В папке уже есть $archive. Выберите другую папку с помощью -Destination."
}

$temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$stage = [IO.Directory]::CreateDirectory((Join-Path $temporaryRoot ('LiveMarkDownEditor-RU-' + [guid]::NewGuid().ToString('N')))).FullName
$temporaryArchive = Join-Path $output ('LiveMarkDownEditor-' + [guid]::NewGuid().ToString('N') + '.tmp')
try {
    & $DotNet publish (Join-Path $repository 'src\UI\UI.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -o $stage
    if ($LASTEXITCODE -ne 0) { throw "Сборка завершилась с кодом $LASTEXITCODE." }
    foreach ($required in 'UI.exe','UI.dll','Руководство.md','LICENSE','Assets\Mermaid\mermaid.min.js','Assets\Mermaid\LICENSE') {
        if (-not [IO.File]::Exists((Join-Path $stage $required))) { throw "В сборке отсутствует $required." }
    }

    $zip = [IO.Compression.ZipFile]::Open($temporaryArchive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $stage -File -Recurse) {
            $entry = $file.FullName.Substring($stage.Length + 1).Replace('\', '/')
            if ($entry -ceq 'UI.exe') { $entry = 'LiveMarkDownEditor-RU.exe' }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }
    [IO.File]::Move($temporaryArchive, $archive)
    Get-FileHash -LiteralPath $archive -Algorithm SHA256
} finally {
    if ([IO.File]::Exists($temporaryArchive)) { [IO.File]::Delete($temporaryArchive) }
    $resolvedStage = [IO.Path]::GetFullPath($stage)
    if ([IO.Path]::GetDirectoryName($resolvedStage).TrimEnd('\') -eq $temporaryRoot.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolvedStage).StartsWith('LiveMarkDownEditor-RU-')) {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
