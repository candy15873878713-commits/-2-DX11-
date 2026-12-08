param([string]$Baseline,[int]$Frames=2048)
# 独立进程、相同资源和往返路线。各组分别记录，结束后汇总失败项。
$ErrorActionPreference='Stop'
$probe=(Resolve-Path "$PSScriptRoot/bin/Release/net8.0-windows7.0/Rendering.dll").Path
$build=(Resolve-Path "$PSScriptRoot/../../Build/Client/Release").Path
$old=(Resolve-Path $Baseline).Path
$current=Join-Path $build Client.dll
Push-Location $build
try {
 $failed=@()
 foreach($case in @(
   @($old,'DX11','Linear',1024,768,'None','0','0','Chinese'),
   @($current,'DX11','Linear',1024,768,'None','0','1','Chinese'),
   @($current,'DX9','Linear',1024,768,'None','0','1','Chinese'),
   @($current,'DX11','Linear',1024,768,'None','1','1','English'),
   @($current,'DX11','Linear',3840,2160,'None','0','0','Chinese'),
   @($current,'DX11','Linear',3840,2160,'Rain','0','0','Chinese'),
   @($current,'DX11','CAS',3840,2160,'Rain','0','0','Chinese'),
   @($current,'DX11','FSR',3840,2160,'Rain','0','0','Chinese'))){
  $dll,$api,$filter,$width,$height,$env:CRYSTAL_ROUTE_WEATHER,$env:CRYSTAL_ROUTE_VSYNC,$env:CRYSTAL_DIALOG_CHECK,$env:CRYSTAL_ROUTE_LANGUAGE=$case
  $env:CRYSTAL_ROUTE_FRAMES=if($env:CRYSTAL_ROUTE_VSYNC -eq "1"){[Math]::Min(256,$Frames)}else{$Frames}
  Write-Output "版本=$dll 输出=$api/$filter 尺寸=$width 天气=$env:CRYSTAL_ROUTE_WEATHER 垂直同步=$env:CRYSTAL_ROUTE_VSYNC"
  & dotnet $probe $dll $api $filter $width $height map $width
  if($LASTEXITCODE){$failed+="$api/$filter/$width"}
 }
 if($failed.Count){throw "未通过：$($failed -join '，')"}
} finally {Pop-Location}
