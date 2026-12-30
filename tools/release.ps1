<#
.SYNOPSIS
  Release 빌드 → 오프라인 하네스 검증 → (선택) GitHub 릴리즈 생성.

.DESCRIPTION
  버전은 mod\Core.cs 의 MelonInfo 에서 읽는다. 태그는 v<버전>.
  기본은 검증만 한다. -Publish 를 주면 gh 로 GitHub 릴리즈에 PLATiNALAB.Mod.dll 을 직접 올린다
  (CHANGELOG.md 의 해당 버전 항목을 릴리즈 노트로 쓴다).
  게임 파일·디컴파일 코드는 포함하지 않는다: 릴리즈 에셋에는 모드 DLL만 들어간다.

.EXAMPLE
  .\tools\release.ps1             # 검증
  .\tools\release.ps1 -Publish    # 검증 + 태그·GitHub 릴리즈 (PLATiNALAB.Mod.dll)
#>
param(
    [switch]$Publish,
    [string]$GameRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$core = Get-Content (Join-Path $root 'mod\Core.cs') -Raw
if ($core -notmatch 'MelonInfo\(typeof\(Core\),\s*"[^"]+",\s*"(?<v>[^"]+)"') { throw 'Core.cs 에서 버전을 찾지 못했습니다.' }
$version = $Matches['v']
if ($version -notmatch '^(?<maj>\d+)\.(?<min>\d+)\.(?<pat>\d+)$') { throw "버전 형식($version)이 major.minor.patch가 아닙니다." }
$verMajor = [int]$Matches['maj']
$verMinor = [int]$Matches['min']
$verPatch = [int]$Matches['pat']
if ($verPatch -ge 50) {
    $nextVer = "$verMajor.$($verMinor + 1).0"
    $msg = "패치 버전($verPatch)이 50 이상입니다. 마이너 버전을 올리고 패치를 0으로 초기화하세요 (권장: $nextVer)."
    if ($Publish) { throw $msg } else { Write-Warning $msg }
}
$tag = "v$version"
Write-Host "버전 $version ($tag)"

if (@(git status --porcelain).Count -gt 0 -and $Publish) { throw '작업 트리가 깨끗하지 않습니다. 먼저 커밋하세요.' }

if ($Publish) {
    # gh release create --target main 은 원격 main 에 태그를 단다 → 로컬 HEAD가 원격 main과 같아야 릴리즈 DLL과 태그 소스가 일치한다
    & git fetch origin main --quiet
    if ($LASTEXITCODE -ne 0) { throw 'git fetch origin main 실패' }
    $head = (& git rev-parse HEAD).Trim()
    $remote = (& git rev-parse origin/main).Trim()
    if ($head -ne $remote) { throw "로컬 HEAD($head)가 origin/main($remote)과 다릅니다. main 으로 머지·푸시한 뒤 배포하세요." }
    & git ls-remote --exit-code --tags origin "refs/tags/$tag" *> $null
    if ($LASTEXITCODE -eq 0) { throw "태그 $tag 가 이미 원격에 있습니다. Core.cs 버전을 올리세요." }
    if (& git tag -l $tag) { throw "태그 $tag 가 이미 로컬에 있습니다. Core.cs 버전을 올리세요." }
    $changelog = Get-Content (Join-Path $root 'CHANGELOG.md') -Raw
    if ($changelog -notmatch "(?m)^## \[$([regex]::Escape($version))\]") { throw "CHANGELOG.md 에 [$version] 항목이 없습니다." }
}

$buildArgs = @('build', 'mod\PLATiNALAB.Mod.csproj', '-c', 'Release')
if ($GameRoot) { $buildArgs += "-p:GameRoot=$GameRoot" }
& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { throw '빌드 실패' }

$harnessArgs = @('run', '--project', 'tools\interop-harness', '-c', 'Release')
$prevGame = $env:PLATINALAB_GAME
try {
    if ($GameRoot) { $env:PLATINALAB_GAME = $GameRoot }
    & dotnet @harnessArgs
    if ($LASTEXITCODE -ne 0) { throw '하네스 검증 실패 (종료 코드 0이어야 배포할 수 있습니다)' }
}
finally {
    if ($GameRoot) { $env:PLATINALAB_GAME = $prevGame }
}

$dll = Join-Path $root 'mod\bin\Release\net6.0\PLATiNALAB.Mod.dll'
if (-not (Test-Path $dll)) { throw "DLL 없음: $dll" }

$dllHash = (Get-FileHash $dll -Algorithm SHA256).Hash
Write-Host "DLL: $dll`nSHA256: $dllHash"

if (-not $Publish) { Write-Host '(-Publish 를 주면 GitHub 릴리즈를 만듭니다)'; return }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

# CHANGELOG 의 해당 버전 항목만 릴리즈 노트로
$log = Get-Content (Join-Path $root 'CHANGELOG.md') -Raw
$pattern = "(?ms)^## \[$([regex]::Escape($version))\][^\r\n]*\r?\n(?<body>.*?)(?=^## \[|\z)"
$notes = if ($log -match $pattern) { $Matches['body'].Trim() } else { "v$version" }
$bt = [char]96
$notes += "`n`n**SHA256** (${bt}PLATiNALAB.Mod.dll${bt}): $bt$dllHash$bt`n`n"
$notes += "설치: ${bt}PLATiNALAB.Mod.dll${bt}을 ${bt}<게임 폴더>\Mods\${bt}에 넣으세요 (MelonLoader 0.7.5 또는 0.7.3)."
$notesFile = Join-Path $dist "notes-$version.md"
# 65차: Windows PowerShell 5.1의 Set-Content -Encoding utf8은 BOM을 붙여 릴리즈 노트 첫 글자가 U+FEFF가 된다 → BOM 없는 UTF-8로 쓴다
[System.IO.File]::WriteAllText($notesFile, $notes, (New-Object System.Text.UTF8Encoding $false))

try {
    & gh release create $tag $dll --title "PLATiNA LAB Custom Mod $tag" --notes-file $notesFile --target main
    if ($LASTEXITCODE -ne 0) { throw 'gh release create 실패' }
}
finally {
    if (Test-Path $notesFile) { Remove-Item $notesFile -Force -ErrorAction SilentlyContinue }
    if ((Test-Path $dist) -and @(Get-ChildItem -Force $dist).Count -eq 0) { Remove-Item $dist -Force -ErrorAction SilentlyContinue }
}
# 55차: 업로드된 에셋이 로컬 DLL과 같은 크기인지 확인한다 (네트워크 중단으로 잘린 업로드·다른 파일 업로드를 배포 직후 잡는다)
$localSize = (Get-Item $dll).Length
$assetJson = & gh release view $tag --json assets
if ($LASTEXITCODE -ne 0) { throw "릴리즈 $tag 확인 실패 (gh release view)" }
$asset = ($assetJson | ConvertFrom-Json).assets | Where-Object { $_.name -eq 'PLATiNALAB.Mod.dll' } | Select-Object -First 1
if ($null -eq $asset) { throw "릴리즈 $tag 에 PLATiNALAB.Mod.dll 에셋이 없습니다" }
if ([long]$asset.size -ne $localSize) { throw "릴리즈 에셋 크기($($asset.size))가 로컬 DLL($localSize)과 다릅니다 — 에셋을 지우고 다시 올리세요" }
Write-Host "에셋 확인: PLATiNALAB.Mod.dll $localSize 바이트 일치"
Write-Host "릴리즈 게시 완료: $tag"
