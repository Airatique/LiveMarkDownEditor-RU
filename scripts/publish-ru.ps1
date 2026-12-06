<#
.SYNOPSIS
    Собирает русский редактор для Windows x64. Параметр -Setup создаёт установщик EXE, по умолчанию создаётся переносимый архив ZIP.
#>
[CmdletBinding()]
param(
    [string] $Destination = (Join-Path $PSScriptRoot '..\artifacts'),
    [string] $DotNet = 'dotnet',
    [switch] $Setup,
    [string] $MakeNsis = 'makensis'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repository = Split-Path -Parent $PSScriptRoot
$output = [IO.Directory]::CreateDirectory($Destination).FullName
$project = Join-Path $repository 'src\UI\UI.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw -Encoding UTF8)).SelectSingleNode('/Project/PropertyGroup/Version').InnerText
$name = if ($Setup) { "LiveMarkDownEditor-RU-$version-win-x64-Setup.exe" } else { 'LiveMarkDownEditor-RU-win-x64.zip' }
$archive = Join-Path $output $name
if (Test-Path -LiteralPath $archive) {
    throw "В папке уже есть $archive. Выберите другую папку с помощью -Destination."
}

$temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$stage = [IO.Directory]::CreateDirectory((Join-Path $temporaryRoot ('LiveMarkDownEditor-RU-' + [guid]::NewGuid().ToString('N')))).FullName
$temporaryArchive = Join-Path $output ('LiveMarkDownEditor-' + [guid]::NewGuid().ToString('N') + '.tmp')
try {
    & $DotNet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -o $stage
    if ($LASTEXITCODE -ne 0) { throw "Сборка завершилась с кодом $LASTEXITCODE." }
    foreach ($required in 'UI.exe','UI.dll','Руководство.md','LICENSE','Assets\Mermaid\mermaid.min.js','Assets\Mermaid\LICENSE') {
        if (-not [IO.File]::Exists((Join-Path $stage $required))) { throw "В сборке отсутствует $required." }
    }

    if ($Setup) {
        Rename-Item -LiteralPath (Join-Path $stage 'UI.exe') -NewName 'LiveMarkDownEditor-RU.exe'
        $shellNew = [IO.Directory]::CreateDirectory((Join-Path $stage 'Assets\ShellNew')).FullName
        [IO.File]::WriteAllBytes((Join-Path $shellNew 'Blank.md'), [byte[]]@())
        $listPath = "$temporaryArchive.nsh"
        $stringsPath = "$temporaryArchive.strings"
        $files = Get-ChildItem -LiteralPath $stage -Recurse -File
        $folders = Get-ChildItem -LiteralPath $stage -Recurse -Directory | Sort-Object { $_.FullName.Length } -Descending
        $entries = @(
            foreach ($file in $files) { 'Delete "$INSTDIR\' + $file.FullName.Substring($stage.Length + 1).Replace('$','$$') + '"' }
            foreach ($folder in $folders) { 'RMDir "$INSTDIR\' + $folder.FullName.Substring($stage.Length + 1).Replace('$','$$') + '"' }
        )
        [IO.File]::WriteAllLines($listPath, [string[]]$entries, [Text.UTF8Encoding]::new($true))
        try {
            # A Win32 RT_STRING block contains 16 length-prefixed UTF-16 strings.
            # IDs 32000 and 32001 label the Explorer command and the new file.
            $writer = [IO.BinaryWriter]::new([IO.File]::Create($stringsPath))
            try {
                foreach ($label in 'Документ Markdown (.md)', 'Документ Markdown') {
                    $writer.Write([uint16]$label.Length)
                    $writer.Write([Text.Encoding]::Unicode.GetBytes($label))
                }
                $writer.Write([byte[]]::new(28))
            } finally { $writer.Dispose() }
            $icon = Join-Path $repository 'src\UI\Assets\app.ico'
            & $MakeNsis /V2 /INPUTCHARSET UTF8 "/DVERSION=$version" "/DPAYLOAD=$stage" "/DAPP_ICON=$icon" "/DSETUP_FILE=$temporaryArchive" "/DUNINSTALL_LIST=$listPath" "/DMARKDOWN_MENU_STRINGS=$stringsPath" (Join-Path $repository 'installer\russian-edition.nsi')
            if ($LASTEXITCODE -ne 0) { throw "Сборка установщика завершилась с кодом $LASTEXITCODE." }
            [IO.File]::Move($temporaryArchive, $archive)
        } finally {
            [IO.File]::Delete($listPath)
            [IO.File]::Delete($stringsPath)
        }
        Get-FileHash -LiteralPath $archive -Algorithm SHA256
        return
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
