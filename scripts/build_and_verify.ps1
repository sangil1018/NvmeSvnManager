param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$ProjectRoot = Split-Path -Parent $PSScriptRoot
$SlnPath = Join-Path $ProjectRoot "NvmeSvnManager.sln"
$AppProj = Join-Path $ProjectRoot "src\NvmeSvnManager\NvmeSvnManager.csproj"
$PublishDir = Join-Path $ProjectRoot "publish"

Write-Host "=== [1/5] .NET 8 SDK 확인 ===" -ForegroundColor Cyan
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Error ".NET 8 SDK가 설치되어 있지 않습니다. 다음 명령으로 설치 후 재실행하세요:`n  winget install Microsoft.DotNet.SDK.8"
}
$sdks = dotnet --list-sdks
Write-Host ($sdks -join "`n")
if (($sdks -join "`n") -notmatch "(?m)^8\.") {
    Write-Warning ".NET 8 SDK가 목록에 보이지 않습니다. 빌드 오류 시 'winget install Microsoft.DotNet.SDK.8'로 설치하세요."
}

Write-Host "`n=== [2/5] NuGet 복원 및 Release 빌드 ===" -ForegroundColor Cyan
dotnet restore $SlnPath
if ($LASTEXITCODE -ne 0) { throw "dotnet restore 실패 (종료 코드: $LASTEXITCODE)" }

dotnet build $SlnPath -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build 실패 (종료 코드: $LASTEXITCODE)" }

Write-Host "`n=== [3/5] 단위 테스트 검수 실행 ===" -ForegroundColor Cyan
dotnet test $SlnPath -c Release --no-build --verbosity normal
if ($LASTEXITCODE -ne 0) { throw "dotnet test 실패 (종료 코드: $LASTEXITCODE)" }

Write-Host "`n=== [4/5] 단일 포터블 EXE 배포 ===" -ForegroundColor Cyan
if (Test-Path $PublishDir) { Remove-Item $PublishDir -Recurse -Force }
$scFlag = if ($SelfContained) { "true" } else { "false" }

dotnet publish $AppProj `
    -c Release `
    -r win-x64 `
    --self-contained $scFlag `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=$scFlag `
    -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 실패 (종료 코드: $LASTEXITCODE)" }

Write-Host "`n=== [5/5] 산출물 검증 ===" -ForegroundColor Cyan
$exePath = Join-Path $PublishDir "NvmeSvnManager.exe"
if (-not (Test-Path $exePath)) {
    Write-Error "최종 실행 파일 생성 실패: $exePath"
}

$info = Get-Item $exePath
$sizeMb = [Math]::Round($info.Length / 1MB, 2)
Write-Host "완료! 최종 실행 파일: $($info.FullName) ($sizeMb MB)" -ForegroundColor Green
