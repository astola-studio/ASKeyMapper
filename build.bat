@echo off
setlocal
echo ==============================================
echo Building ASKeyMapper
echo ==============================================

set CSC_PATH=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC_PATH%" (
    echo Error: Windows C# compiler not found at %CSC_PATH%
    exit /b 1
)

if not exist bin mkdir bin

echo Compiling C# sources...
"%CSC_PATH%" /target:winexe /platform:anycpu /optimize+ /out:bin\ASKeyMapper.exe /recurse:src\*.cs /reference:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll

if %ERRORLEVEL% EQU 0 (
    echo.
    echo Build Successful: bin\ASKeyMapper.exe
) else (
    echo.
    echo Build Failed with error code %ERRORLEVEL%
    exit /b %ERRORLEVEL%
)
