param([Parameter(Mandatory)][string]$BaselineServer)
# 从基线只读加载数据库和协议库，在独立加载上下文内验证双向封包。
$ErrorActionPreference='Stop'
$old=(Resolve-Path $BaselineServer).Path
$new=(Resolve-Path "$PSScriptRoot/../../Build/Server/Release").Path
$prev=[Environment]::CurrentDirectory
try {
 foreach($file in 'Server.MirDB','Server.MirADB'){
  if(!(Test-Path "$old/$file") -or !(Test-Path "$new/$file")){throw "缺少基线数据 $file"}
  if((Get-FileHash "$old/$file").Hash -ne (Get-FileHash "$new/$file").Hash){throw "基线数据发生变化 $file"}
 }
 [Environment]::CurrentDirectory=$new
 $server=[Reflection.Assembly]::LoadFrom("$new/Server.Library.dll")
 $shared=[Reflection.Assembly]::LoadFrom("$new/Shared.dll")
 $world=$server.GetType('Server.MirEnvir.Envir',$true).GetProperty('Main').GetValue($null)
 if(!$world.LoadDB()){throw '旧世界数据加载失败'}
 $buffs=$server.GetType('Server.MirDatabase.BuffInfo',$true).GetMethod('Load').Invoke($null,@())
 foreach($buff in $buffs){$world.BuffInfoList.Add($buff)}
 $world.LoadAccounts()
 if(!$world.MapInfoList.Count -or !$world.ItemInfoList.Count){throw '数据库记录为空'}
 "PASS 旧数据逐字节一致，加载 $($world.MapInfoList.Count) 张地图、$($world.MonsterInfoList.Count) 种怪物、$($world.ItemInfoList.Count) 种物品、$($world.AccountList.Count) 个账号。"
 $context=[Runtime.Loader.AssemblyLoadContext]::new('OriginalCrystal',$true)
 $original=$context.LoadFromAssemblyPath("$old/Shared.dll")
 foreach($pair in @(@($original,$shared),@($shared,$original))){
  $sender,$receiver=$pair
  foreach($side in 'Server','Client'){
   $name=$side+'Packets.KeepAlive'
   $packet=[Activator]::CreateInstance($sender.GetType($name,$true))
   $packet.Time=123456789
   $wire=[byte[]]$packet.GetPacketBytes()
   $base=$receiver.GetType('Packet',$true)
   $base.GetField('IsServer').SetValue($null,$side -eq 'Client')
   $values=[object[]]@($wire,$null)
   $result=$base.GetMethod('ReceivePacket').Invoke($null,$values)
   if($result.Time -ne $packet.Time -or $result.GetType().FullName -ne $name -or $values[1].Length){throw "协议往返失败 $name"}
  }
 }
 'PASS 原版与新版双向序列化、解析客户端和服务端心跳封包。'
} finally {[Environment]::CurrentDirectory=$prev}
