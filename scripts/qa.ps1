param(
    [switch]$NoRestore,
    [switch]$SmokeTest
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot

try {
    Write-Host "==> Building wamp (Release, warnings as errors)..." -ForegroundColor Cyan
    $buildArgs = @("build", "wamp.csproj", "-c", "Release", "-p:TreatWarningsAsErrors=true")
    if ($NoRestore) { $buildArgs += "--no-restore" }
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "wamp Release build failed." }

    Write-Host "==> Running automated QA suite..." -ForegroundColor Cyan
    $qaArgs = @("run", "--project", "tests\wamp.QA\wamp.QA.csproj", "-c", "Release")
    if ($NoRestore) { $qaArgs += "--no-restore" }
    & dotnet @qaArgs
    if ($LASTEXITCODE -ne 0) { throw "wamp QA suite failed." }

    if ($SmokeTest) {
        Write-Host "==> Running UI startup smoke test..." -ForegroundColor Cyan
        $exe = Join-Path $repoRoot "bin\Release\net9.0-windows10.0.26100.0\wamp.exe"
        $p = Start-Process -FilePath $exe -PassThru
        Start-Sleep -Milliseconds 2500
        $p.Refresh()
        if ($p.HasExited -or !$p.Responding -or $p.MainWindowHandle -eq 0) {
            if (!$p.HasExited) { Stop-Process -Id $p.Id -Force }
            throw "UI smoke test failed (Exited=$($p.HasExited), Responding=$($p.Responding), HWND=$($p.MainWindowHandle))."
        }
        $null = $p.CloseMainWindow()
        Start-Sleep -Milliseconds 500
        if (!$p.HasExited) { Stop-Process -Id $p.Id -Force }
        Write-Host "[PASS] UI smoke test (HWND=$($p.MainWindowHandle), Responding=True)" -ForegroundColor Green
    }

    Write-Host "==> All QA gates passed." -ForegroundColor Green
}
finally {
    Pop-Location
}
