param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sourceBytes = [IO.File]::ReadAllBytes($Source)
$version = [BitConverter]::ToInt32($sourceBytes,0)
if ($version -ne 3) { throw "Unsupported Title.Lib version $version" }
$output = [IO.MemoryStream]::new()
$output.Write($sourceBytes,0,$sourceBytes.Length)
function Caption($x,$y,$w,$h,$text,$px,$style='panel') {
    [pscustomobject]@{X=$x;Y=$y;W=$w;H=$h;Text=$text;Px=$px;Style=$style}
}
function Localize([int]$id, $captions) {
    $slot=12+4*$id
    $old=[BitConverter]::ToInt32($sourceBytes,$slot)
    $width=[BitConverter]::ToInt16($sourceBytes,$old)
    $height=[BitConverter]::ToInt16($sourceBytes,$old+2)
    if ($sourceBytes[$old+12] -ge 128) { throw "Unexpected mask on $id" }
    $length=[BitConverter]::ToInt32($sourceBytes,$old+13)
    $packed=[IO.MemoryStream]::new($sourceBytes,$old+17,$length)
    $inflate=[IO.Compression.GzipStream]::new($packed,[IO.Compression.CompressionMode]::Decompress)
    $raw=[IO.MemoryStream]::new()
    $inflate.CopyTo($raw); $inflate.Dispose(); $packed.Dispose()
    $pixels=$raw.ToArray(); $raw.Dispose()
    if ($pixels.Length -ne $width*$height*4) { throw "Unexpected image size on $id" }
    $lock=[Runtime.InteropServices.GCHandle]::Alloc($pixels,[Runtime.InteropServices.GCHandleType]::Pinned)
    try {
        $bmp=[Drawing.Bitmap]::new($width,$height,$width*4,[Drawing.Imaging.PixelFormat]::Format32bppArgb,$lock.AddrOfPinnedObject())
        foreach ($c in $captions) {
            $rect=[Drawing.Rectangle]::new($c.X,$c.Y,$c.W,$c.H)
            if ($rect.Right -gt $width -or $rect.Bottom -gt $height) { throw "Caption outside sprite $id" }
            $g=[Drawing.Graphics]::FromImage($bmp)
            $g.CompositingMode=[Drawing.Drawing2D.CompositingMode]::SourceCopy
            if ($c.Style -eq 'clear') { $g.Clear([Drawing.Color]::Transparent) }
            else {
                # Sample the same unlettered column on every row to retain the button's bevel and lighting.
                for ($y=$rect.Top;$y -lt $rect.Bottom;$y++) {
                    $color=$bmp.GetPixel([Math]::Max(0,$rect.Left-1),$y)
                    $brush=[Drawing.SolidBrush]::new($color)
                    $g.FillRectangle($brush,$rect.Left,$y,$rect.Width,1); $brush.Dispose()
                }
            }
            $g.CompositingMode=[Drawing.Drawing2D.CompositingMode]::SourceOver
            $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
            $font=[Drawing.Font]::new('Microsoft YaHei',$c.Px,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
            $fmt=[Drawing.StringFormat]::new()
            $fmt.Alignment=[Drawing.StringAlignment]::Center
            $fmt.LineAlignment=[Drawing.StringAlignment]::Center
            $fmt.FormatFlags=[Drawing.StringFormatFlags]::NoWrap
            $ink=if ($id -eq 169) {[Drawing.Color]::Silver} else {[Drawing.Color]::FromArgb(255,247,230,194)}
            $brush=[Drawing.SolidBrush]::new($ink)
            $box=[Drawing.RectangleF]::new($rect.X,$rect.Y,$rect.Width,$rect.Height)
            $shadow=[Drawing.RectangleF]::new($rect.X+1,$rect.Y+1,$rect.Width,$rect.Height)
            $g.DrawString($c.Text,$font,[Drawing.Brushes]::Black,$shadow,$fmt)
            $g.DrawString($c.Text,$font,$brush,$box,$fmt)
            $brush.Dispose(); $fmt.Dispose(); $font.Dispose(); $g.Dispose()
        }
        $bmp.Dispose()
    } finally { $lock.Free() }
    $data=[IO.MemoryStream]::new()
    $gzip=[IO.Compression.GzipStream]::new($data,[IO.Compression.CompressionLevel]::Optimal,$true)
    $gzip.Write($pixels,0,$pixels.Length); $gzip.Dispose()
    $newOffset=[int]$output.Length
    $output.Position=$slot; $output.Write([BitConverter]::GetBytes($newOffset),0,4)
    $output.Position=$newOffset; $output.Write($sourceBytes,$old,13)
    $output.Write([BitConverter]::GetBytes([int]$data.Length),0,4)
    $data.WriteTo($output); $data.Dispose()
}
Localize 30 (Caption 0 0 102 24 '游戏登录' 18 clear)
Localize 31 (Caption 0 0 32 20 '账号' 13 clear)
Localize 32 (Caption 0 0 32 20 '密码' 13 clear)
Localize 40 (Caption 0 0 84 19 '选择角色' 14 clear)
foreach ($id in 320..322) { Localize $id (Caption 7 9 34 27 '登录' 14) }
$buttons=@{323='注册账号';326='修改密码';329='退出';332='安全键盘';340='进入游戏';343='创建角色';346='删除角色';349='制作人员';352='退出游戏'}
foreach ($base in $buttons.Keys) {
    foreach ($id in $base..($base+2)) { Localize $id (Caption 7 4 84 16 $buttons[$base] 12) }
}
foreach ($id in 660..669) {
    Localize $id @((Caption 59 7 45 17 '名称' 12),(Caption 59 26 45 16 '等级' 12),(Caption 142 26 34 16 '职业' 12))
}
$inventory=@{197='物品一';737='物品一';168='物品二';169='物品二';738='物品二';198='任务';739='任务'}
foreach ($id in $inventory.Keys) { Localize $id (Caption 6 5 59 16 $inventory[$id] 12) }
$tabs=@('人物','基础属性','进阶属性','技能')
$inactive=@()
for ($i=0;$i -lt 4;$i++) {
    Localize (500+$i) (Caption 5 3 51 16 $tabs[$i] 11)
    $inactive+=Caption (13+62*$i) 73 51 16 $tabs[$i] 11
}
Localize 504 $inactive
$stats=@{506=@('生命值','魔法值','防御','魔法防御','攻击','魔法','道术','暴击率','暴击伤害','攻击速度','准确','敏捷','幸运');507=@('经验进度','背包负重','穿戴负重','腕力','魔法抗性','毒物抗性','生命恢复','魔法恢复','中毒恢复','神圣','冰冻','毒素')}
foreach ($id in $stats.Keys) {
    $rows=@()
    for ($i=0;$i -lt $stats[$id].Count;$i++) { $rows+=Caption 9 (20+18*$i) 101 16 $stats[$id][$i] 12 }
    Localize $id $rows
}
[IO.File]::WriteAllBytes($Destination,$output.ToArray())
$output.Dispose()
