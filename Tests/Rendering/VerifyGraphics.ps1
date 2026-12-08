param([string]$GameDirectory = "")
$ErrorActionPreference = "Stop"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "Install .NET 8 SDK first" }
$Root = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" }
}
Invoke-Dotnet build (Join-Path $Root "Client/Client.csproj") -c Release
Invoke-Dotnet build (Join-Path $Root "Server.MirForms/Server.csproj") -c Release
Invoke-Dotnet build (Join-Path $Root "Tests/Rendering/Rendering.csproj") -c Release
$Client = Join-Path $Root "Build/Client/Release/Client.dll"
$Test = Join-Path $Root "Tests/Rendering/bin/Release/net8.0-windows7.0/Rendering.dll"
if (!(Test-Path $Client) -or !(Test-Path $Test)) { throw "Build outputs not found" }
Push-Location (Split-Path $Client)
try {
    $env:CRYSTAL_WEATHER_CHECK="1"
    # 测试失败立即停止，禁止部署；各后端独立进程。
    Invoke-Dotnet $Test $Client DX9 Linear 1024 768
    Invoke-Dotnet $Test $Client DX11 Linear 1024 768
    Invoke-Dotnet $Test $Client DX11 FSR 1920 1080
    Invoke-Dotnet $Test $Client DX11 CAS 1920 1080
    Invoke-Dotnet $Test $Client --offscreen Warp
    Invoke-Dotnet $Test $Client --weather-audio
    Invoke-Dotnet $Test $Client --weather-profile
    Invoke-Dotnet $Test $Client --weather-packet
    if ($GameDirectory) {
        $GameDirectory=(Resolve-Path $GameDirectory).Path
        Push-Location $GameDirectory
        try {
            Invoke-Dotnet $Test $Client DX9 Linear 1024 768 map 1024
            Invoke-Dotnet $Test $Client DX11 Linear 1024 768 map 1024
            Invoke-Dotnet $Test $Client DX11 FSR 2560 1440 map 2560
        } finally { Pop-Location }
    }
} finally { Remove-Item Env:CRYSTAL_WEATHER_CHECK -ErrorAction SilentlyContinue; Pop-Location }
