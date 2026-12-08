[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$Root=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$Target=(Resolve-Path -LiteralPath $GameDirectory).Path
if (!(Test-Path -LiteralPath (Join-Path $Target 'Map') -PathType Container)) { throw 'Game directory must contain Map folder' }
if (!(Test-Path -LiteralPath (Join-Path $Target 'Client.exe') -PathType Leaf)) { throw 'Client.exe not found; custom executable names require manual deployment' }
if (Get-Process -Name Client,Mir2 -ErrorAction SilentlyContinue) { throw 'Close game clients before validation and deployment' }
# 每次部署前重新编译、运行实际地图与 GPU 回归；失败不得覆盖任何运行文件。
& (Join-Path $PSScriptRoot 'VerifyGraphics.ps1') -GameDirectory $Target
$Build=(Resolve-Path (Join-Path $Root 'Build/Client/Release')).Path
if ($Build -eq $Target) { throw 'Source and target must be different' }
# 只更新客户端运行文件，保留设置、地图、账号、数据、资源和天气规则。
$Files=@(Get-ChildItem -LiteralPath $Build -File | Where-Object {
    $_.Extension -eq '.dll' -or $_.Name -in @('Client.exe','Client.deps.json','Client.runtimeconfig.json')
})
foreach($required in @('Client.exe','Client.dll','Shared.dll','Client.deps.json','Client.runtimeconfig.json')) {
    if ($required -notin $Files.Name) { throw "Missing build output: $required" }
}
Write-Host "Verified candidate: $($Files.Count) runtime files => $Target"
if (!$Apply) { Write-Host 'Validation only. Use -Apply to deploy.'; return }
if (Get-Process -Name Client,Mir2 -ErrorAction SilentlyContinue) { throw 'Close game clients before deployment' }
$Backup=Join-Path $Target ('_graphics_backup_'+(Get-Date -Format 'yyyyMMdd_HHmmss_fff'))
New-Item -ItemType Directory -Path $Backup | Out-Null
$Existing=@();$Created=@()
foreach($file in $Files) {
    $dest=Join-Path $Target $file.Name
    if(Test-Path -LiteralPath $dest) {
        Copy-Item -LiteralPath $dest -Destination (Join-Path $Backup $file.Name)
        $Existing+=$file.Name
    } else { $Created+=$file.Name }
}
@{Existing=$Existing;Created=$Created;Target=$Target} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Backup 'manifest.json') -Encoding UTF8
try {
    foreach($file in $Files) {
        $dest=Join-Path $Target $file.Name
        Copy-Item -LiteralPath $file.FullName -Destination $dest -Force
        if((Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) { throw "Hash mismatch: $($file.Name)" }
    }
} catch {
    & (Join-Path $PSScriptRoot 'RollbackGraphicsClient.ps1') -BackupDirectory $Backup
    throw
}
Write-Host "Deployment completed; rollback backup: $Backup"
