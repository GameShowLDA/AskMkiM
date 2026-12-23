param(
  [string]$OutputDirectory,
  [ValidateSet('Debug', 'Release')]
  [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
  $OutputDirectory = Join-Path $repositoryRoot "artifacts\AskMkiM.Publish.$Configuration.$(Get-Date -Format 'yyyyMMdd-HHmmss')"
}
$publish = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $publish) {
  if (!(Test-Path -LiteralPath $publish -PathType Container) -or @(Get-ChildItem -LiteralPath $publish -Force).Count -gt 0) {
    throw "Выберите новый или пустой каталог публикации: $publish"
  }
}
$build = Join-Path $repositoryRoot "Bin\PublishBuild-$([Guid]::NewGuid().ToString('N'))"
$project = Join-Path $repositoryRoot 'MainWindow\MainWindowProgram.csproj'
dotnet publish $project -c $Configuration -r win-x64 --self-contained true -o $publish "-p:OutputPath=$build\"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$exe = Join-Path $publish 'AskMkiM.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Опубликованный AskMkiM.exe не найден.' }
$dlls = @(Get-ChildItem -LiteralPath $publish -File -Recurse -Filter '*.dll')
if ($dlls.Count -gt 0) { throw "Single-file publication contains $($dlls.Count) loose DLL files: $publish" }
$versionInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
$buildId = $versionInfo.ProductVersion
if ([string]::IsNullOrWhiteSpace($buildId)) { throw 'Не удалось определить версию опубликованного EXE.' }
$version = ($buildId -split '\+')[0]
$metadata = [ordered]@{
  Version = $version
  BuildIdentifier = $buildId
  ExecutableSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
}
$metadata | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $publish 'build-manifest.json') -Encoding UTF8
Write-Host "Автономная публикация готова: $publish"
Write-Host "Файл $exe содержит .NET для Windows x64; справка и внешние ресурсы остаются рядом."