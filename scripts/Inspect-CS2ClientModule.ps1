[CmdletBinding()]
param(
    [string]$GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive',
    [string]$ModulePath = '',
    [string]$OutputPath = ''
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ModulePath)) {
    $ModulePath = Join-Path $GameRoot 'game\csgo\bin\win64\client.dll'
}
if (-not (Test-Path -LiteralPath $ModulePath -PathType Leaf)) {
    throw "client.dll não encontrada: $ModulePath"
}

$resolvedPath = (Resolve-Path -LiteralPath $ModulePath).Path
$bytes = [System.IO.File]::ReadAllBytes($resolvedPath)
if ($bytes.Length -lt 256) { throw 'Arquivo pequeno demais para ser uma imagem PE válida.' }

function Read-U16([byte[]]$Data, [int]$Offset) {
    if ($Offset -lt 0 -or ($Offset + 2) -gt $Data.Length) { throw "Offset U16 fora do arquivo: $Offset" }
    return [BitConverter]::ToUInt16($Data, $Offset)
}
function Read-U32([byte[]]$Data, [int]$Offset) {
    if ($Offset -lt 0 -or ($Offset + 4) -gt $Data.Length) { throw "Offset U32 fora do arquivo: $Offset" }
    return [BitConverter]::ToUInt32($Data, $Offset)
}
function Read-U64([byte[]]$Data, [int]$Offset) {
    if ($Offset -lt 0 -or ($Offset + 8) -gt $Data.Length) { throw "Offset U64 fora do arquivo: $Offset" }
    return [BitConverter]::ToUInt64($Data, $Offset)
}
function Read-AsciiZ([byte[]]$Data, [int]$Offset, [int]$Limit = 512) {
    if ($Offset -lt 0 -or $Offset -ge $Data.Length) { return '' }
    $end = [Math]::Min($Data.Length, $Offset + $Limit)
    $cursor = $Offset
    while ($cursor -lt $end -and $Data[$cursor] -ne 0) { $cursor++ }
    if ($cursor -le $Offset) { return '' }
    return [Text.Encoding]::ASCII.GetString($Data, $Offset, $cursor - $Offset)
}

if ((Read-U16 $bytes 0) -ne 0x5A4D) { throw 'Assinatura DOS MZ ausente.' }
$peOffset = [int](Read-U32 $bytes 0x3C)
if ($peOffset -lt 64 -or ($peOffset + 24) -gt $bytes.Length) { throw 'Ponteiro PE inválido.' }
if ($bytes[$peOffset] -ne 0x50 -or $bytes[$peOffset + 1] -ne 0x45 -or
    $bytes[$peOffset + 2] -ne 0 -or $bytes[$peOffset + 3] -ne 0) {
    throw 'Assinatura PE inválida.'
}

$coff = $peOffset + 4
$machine = Read-U16 $bytes $coff
$sectionCount = Read-U16 $bytes ($coff + 2)
$timestamp = Read-U32 $bytes ($coff + 4)
$optionalSize = Read-U16 $bytes ($coff + 16)
$characteristics = Read-U16 $bytes ($coff + 18)
$optional = $coff + 20
$magic = Read-U16 $bytes $optional

if ($magic -eq 0x20B) {
    $format = 'PE32+'
    $imageBase = Read-U64 $bytes ($optional + 24)
    $directoryCount = Read-U32 $bytes ($optional + 108)
    $directoryStart = $optional + 112
}
elseif ($magic -eq 0x10B) {
    $format = 'PE32'
    $imageBase = Read-U32 $bytes ($optional + 28)
    $directoryCount = Read-U32 $bytes ($optional + 92)
    $directoryStart = $optional + 96
}
else { throw ('Formato PE opcional desconhecido: 0x{0:X}' -f $magic) }

$entryPoint = Read-U32 $bytes ($optional + 16)
$sectionAlignment = Read-U32 $bytes ($optional + 32)
$fileAlignment = Read-U32 $bytes ($optional + 36)
$sizeOfImage = Read-U32 $bytes ($optional + 56)
$sizeOfHeaders = Read-U32 $bytes ($optional + 60)
$subsystem = Read-U16 $bytes ($optional + 68)
$dllCharacteristics = Read-U16 $bytes ($optional + 70)

$sectionTable = $optional + $optionalSize
$sections = [System.Collections.Generic.List[object]]::new()
for ($i = 0; $i -lt $sectionCount; $i++) {
    $offset = $sectionTable + ($i * 40)
    if (($offset + 40) -gt $bytes.Length) { throw 'Tabela de seções truncada.' }
    $name = Read-AsciiZ $bytes $offset 8
    $sections.Add([pscustomobject]@{
        Name = $name
        VirtualSize = Read-U32 $bytes ($offset + 8)
        VirtualAddress = Read-U32 $bytes ($offset + 12)
        RawSize = Read-U32 $bytes ($offset + 16)
        RawOffset = Read-U32 $bytes ($offset + 20)
        Characteristics = ('0x{0:X8}' -f (Read-U32 $bytes ($offset + 36)))
    })
}

function Convert-RvaToOffset([uint32]$Rva, [object[]]$SectionList, [uint32]$HeaderSize, [int]$FileLength) {
    if ($Rva -lt $HeaderSize -and $Rva -lt $FileLength) { return [int]$Rva }
    foreach ($section in $SectionList) {
        $span = [Math]::Max([double]$section.VirtualSize, [double]$section.RawSize)
        $start = [double]$section.VirtualAddress
        if ([double]$Rva -ge $start -and [double]$Rva -lt ($start + $span)) {
            $delta = [double]$Rva - $start
            if ($delta -ge $section.RawSize) { return -1 }
            $fileOffset = [double]$section.RawOffset + $delta
            if ($fileOffset -ge 0 -and ($fileOffset + 1) -lt $FileLength) { return [int]$fileOffset }
        }
    }
    return -1
}

$exportNames = [System.Collections.Generic.List[string]]::new()
$importModules = [System.Collections.Generic.List[string]]::new()
$exportRva = [uint32]0
$importRva = [uint32]0
if ($directoryCount -gt 0) { $exportRva = Read-U32 $bytes $directoryStart }
if ($directoryCount -gt 1) { $importRva = Read-U32 $bytes ($directoryStart + 8) }

$exportNameCount = [uint32]0
if ($exportRva -ne 0) {
    $exportOffset = Convert-RvaToOffset $exportRva $sections.ToArray() $sizeOfHeaders $bytes.Length
    if ($exportOffset -ge 0) {
        $exportNameCount = Read-U32 $bytes ($exportOffset + 24)
        $namesRva = Read-U32 $bytes ($exportOffset + 32)
        $namesOffset = Convert-RvaToOffset $namesRva $sections.ToArray() $sizeOfHeaders $bytes.Length
        if ($namesOffset -ge 0) {
            $limit = [Math]::Min([int]$exportNameCount, 256)
            for ($i = 0; $i -lt $limit; $i++) {
                $nameRva = Read-U32 $bytes ($namesOffset + ($i * 4))
                $nameOffset = Convert-RvaToOffset $nameRva $sections.ToArray() $sizeOfHeaders $bytes.Length
                if ($nameOffset -ge 0) {
                    $name = Read-AsciiZ $bytes $nameOffset 256
                    if ($name) { $exportNames.Add($name) }
                }
            }
        }
    }
}

if ($importRva -ne 0) {
    $importOffset = Convert-RvaToOffset $importRva $sections.ToArray() $sizeOfHeaders $bytes.Length
    if ($importOffset -ge 0) {
        for ($i = 0; $i -lt 512; $i++) {
            $descriptor = $importOffset + ($i * 20)
            if (($descriptor + 20) -gt $bytes.Length) { break }
            $allZero = $true
            for ($j = 0; $j -lt 5; $j++) {
                if ((Read-U32 $bytes ($descriptor + ($j * 4))) -ne 0) { $allZero = $false; break }
            }
            if ($allZero) { break }
            $nameRva = Read-U32 $bytes ($descriptor + 12)
            $nameOffset = Convert-RvaToOffset $nameRva $sections.ToArray() $sizeOfHeaders $bytes.Length
            if ($nameOffset -ge 0) {
                $name = Read-AsciiZ $bytes $nameOffset 260
                if ($name) { $importModules.Add($name) }
            }
        }
    }
}

$machineName = switch ($machine) {
    0x8664 { 'AMD64 / x64' }
    0x014C { 'I386 / x86' }
    0xAA64 { 'ARM64' }
    default { 'Desconhecida' }
}
$subsystemName = switch ($subsystem) {
    2 { 'Windows GUI' }
    3 { 'Windows CUI' }
    10 { 'EFI Application' }
    default { "Outro ($subsystem)" }
}
$sha = (Get-FileHash -LiteralPath $resolvedPath -Algorithm SHA256).Hash
$version = (Get-Item -LiteralPath $resolvedPath).VersionInfo

$report = [pscustomobject]@{
    File = $resolvedPath
    LengthBytes = $bytes.Length
    SHA256 = $sha
    FileVersion = $version.FileVersion
    ProductVersion = $version.ProductVersion
    Machine = ('0x{0:X4}' -f $machine)
    Architecture = $machineName
    Format = $format
    SectionCount = $sectionCount
    CoffTimestamp = $timestamp
    ImageBase = ('0x{0:X}' -f $imageBase)
    EntryPointRva = ('0x{0:X8}' -f $entryPoint)
    SizeOfImage = $sizeOfImage
    SectionAlignment = $sectionAlignment
    FileAlignment = $fileAlignment
    Subsystem = $subsystemName
    DllCharacteristics = ('0x{0:X4}' -f $dllCharacteristics)
    FileCharacteristics = ('0x{0:X4}' -f $characteristics)
    Sections = @($sections)
    ImportModuleCount = $importModules.Count
    ImportModules = @($importModules | Sort-Object -Unique)
    ExportNameCountReported = $exportNameCount
    ExportNamesListed = @($exportNames)
    ExportNamesTruncated = ($exportNameCount -gt 256)
    InspectionMode = 'Static file inspection only; no process access, injection, memory reads or writes.'
}

if ($machine -ne 0x8664) {
    Write-Warning ("A DLL não está marcada como AMD64/x64 (machine=0x{0:X4})." -f $machine)
}
$json = $report | ConvertTo-Json -Depth 6
Write-Output $json
if (-not [string]::IsNullOrWhiteSpace($OutputPath)) {
    $destination = [System.IO.Path]::GetFullPath($OutputPath)
    $parent = Split-Path -Parent $destination
    if ($parent -and -not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    Set-Content -LiteralPath $destination -Value $json -Encoding UTF8
    Write-Host "Relatório salvo em: $destination" -ForegroundColor Green
}
