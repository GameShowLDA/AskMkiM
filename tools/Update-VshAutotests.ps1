param(
  [Parameter(Mandatory)][string]$ArchiveRoot
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$utf8 = [System.Text.UTF8Encoding]::new($false)
$root = (Resolve-Path -LiteralPath $ArchiveRoot).Path
$archive = Join-Path $root 'ВШ.apktt'
$fixture = Join-Path $PSScriptRoot '../Ask.Engine.UnitTests/ControlCommandAnalyser/VshGroupAutotestCases.json'
$cases = @(Get-Content -LiteralPath $fixture -Raw -Encoding UTF8 | ConvertFrom-Json)
if (!(Test-Path -LiteralPath $archive -PathType Leaf)) { throw "Архив ВШ не найден: $archive" }
$stamp = [Guid]::NewGuid().ToString('N')
$temp = Join-Path $root "ВШ.$stamp.tmp"
$backup = Join-Path $root "ВШ.apktt.$stamp.bak"
function Read-EntryText($entry) {
  $reader = [System.IO.StreamReader]::new($entry.Open(), $utf8)
  try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}
function Write-EntryText($zip, $name, $value) {
  $writer = [System.IO.StreamWriter]::new($zip.CreateEntry($name).Open(), $utf8)
  try { $writer.Write($value) } finally { $writer.Dispose() }
}
function EntryHash($entry) {
  $stream = $entry.Open()
  try {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { [Convert]::ToHexString($sha.ComputeHash($stream)) } finally { $sha.Dispose() }
  } finally { $stream.Dispose() }
}
$originalHash = (Get-FileHash -LiteralPath $archive).Hash
$original = [IO.Compression.ZipFile]::OpenRead($archive)
$oldEntries = @{}
try {
  $manifest = Read-EntryText ($original.GetEntry('manifest.json')) | ConvertFrom-Json
  if ($manifest.kind -ne 'ask.translation-tests' -or $manifest.command -ne 'ВШ' -or $manifest.version -notin 8,17) {
    throw "Неизвестный формат архива ВШ."
  }
  $prior = @($manifest.cases)
  $ids = @{}
  foreach ($item in $prior) {
    if($ids.ContainsKey($item.id)){throw "Повтор ID в существующем архиве: $($item.id)"}
    $ids[$item.id] = $true
  }
  $additions = @($cases | Where-Object { !$ids.ContainsKey($_.id) })
  if (!$additions.Count) {
    Write-Output "Новых эталонов нет. Всего: $($prior.Count)"
    return
  }
  $output = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
  try {
    foreach ($entry in $original.Entries) {
      if ($entry.FullName -eq 'manifest.json') { continue }
      $oldEntries[$entry.FullName] = EntryHash $entry
      $inputStream = $entry.Open()
      $outputStream = $output.CreateEntry($entry.FullName).Open()
      try { $inputStream.CopyTo($outputStream) } finally {
        $outputStream.Dispose(); $inputStream.Dispose()
      }
    }
    $newEntries = foreach ($item in $additions) {
      $id = ([Guid]$item.id).ToString('N')
      Write-EntryText $output "cases/$id.pkw" $item.source
      $obj = [ordered]@{}
      foreach ($property in $item.PSObject.Properties) {
        if ($property.Name -ne 'source') { $obj[$property.Name] = $property.Value }
      }
      [pscustomobject]$obj
    }
    $manifest.cases = @($prior) + @($newEntries)
    $manifest.version = 17
    Write-EntryText $output 'manifest.json' ($manifest | ConvertTo-Json -Depth 40)
  } finally { $output.Dispose() }
} finally { $original.Dispose() }

# Сверяем содержимое каждого старого файла и все поля прежних эталонов.
$staged = [IO.Compression.ZipFile]::OpenRead($temp)
try {
  $result = Read-EntryText ($staged.GetEntry('manifest.json')) | ConvertFrom-Json
  if ($result.cases.Count -ne ($prior.Count + $additions.Count) -or
      $staged.Entries.Count -ne ($result.cases.Count + 1)) { throw "Неверное количество сценариев." }
  for ($i = 0; $i -lt $prior.Count; $i++) {
    if (($prior[$i] | ConvertTo-Json -Depth 40 -Compress) -cne ($result.cases[$i] | ConvertTo-Json -Depth 40 -Compress)) {
      throw "Старый эталон изменён: $($prior[$i].name)"
    }
  }
  foreach ($name in $oldEntries.Keys) {
    $entry = $staged.GetEntry($name)
    if (!$entry -or (EntryHash $entry) -ne $oldEntries[$name]) { throw "Старый исходник изменён: $name" }
  }
  foreach ($item in $additions) {
    $id = ([Guid]$item.id).ToString('N')
    if ((Read-EntryText ($staged.GetEntry("cases/$id.pkw"))) -cne $item.source) {
      throw "Не удалось записать исходник: $($item.name)"
    }
  }
} finally { $staged.Dispose() }

if ((Get-FileHash -LiteralPath $archive).Hash -ne $originalHash) {
  throw "Архив изменился во время подготовки. Повторите обновление."
}
[IO.File]::Replace($temp, $archive, $backup)
if ((Get-FileHash -LiteralPath $backup).Hash -ne $originalHash) { throw "Резервная копия не совпала с исходником." }
[pscustomobject]@{ Archive=$archive; Backup=$backup; Old=$prior.Count; Added=$additions.Count; Total=$result.cases.Count; Version=$result.version }