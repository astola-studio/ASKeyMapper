$cscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $cscPath)) {
    Write-Error "Windows C# compiler not found at $cscPath"
    exit 1
}

if (-not (Test-Path "bin")) {
    New-Item -ItemType Directory -Path "bin" | Out-Null
}

Write-Host "Compiling ASKeyMapper..." -ForegroundColor Cyan
& $cscPath /target:winexe /platform:anycpu /optimize+ /out:bin\ASKeyMapper.exe /recurse:src\*.cs /reference:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll

if ($LASTEXITCODE -eq 0) {
    Write-Host "Build Successful! Executable: bin\ASKeyMapper.exe" -ForegroundColor Green
} else {
    Write-Host "Build Failed with exit code $LASTEXITCODE" -ForegroundColor Red
    exit $LASTEXITCODE
}
