param([Parameter(Mandatory)][string]$BaselineClient)
# 对照和新版在相同资源目录下运行，每种组合独立建立设备并关闭。
$ErrorActionPreference='Stop'
$probe=(Resolve-Path "$PSScriptRoot/bin/Release/net8.0-windows7.0/Rendering.dll").Path
$build=(Resolve-Path "$PSScriptRoot/../../Build/Client/Release").Path
$old=(Resolve-Path $BaselineClient).Path
$new=Join-Path $build Client.dll
Push-Location $build
try {
 $failures=0
 foreach($test in @(@($old,'DX9','Linear',1280,960,'map'),@($new,'DX9','Linear',1280,960,'map'),@($new,'DX11','Linear',1280,960,'map'),@($new,'DX11','FSR',2560,1440,'map',2560),@($new,'DX11','CAS',3840,2160,'map',3840))){
  Write-Output "测试 $($test -join ' ')"
  & dotnet $probe @test
  if($LASTEXITCODE){$failures++}
 }
 if($failures){throw "$failures 组渲染测试未通过"}
} finally {Pop-Location}
