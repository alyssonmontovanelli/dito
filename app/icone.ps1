# Desenha o ícone do Dito (uma pena cuja escrita vira onda sonora) e gera dito.ico e gravando.ico.
Add-Type -AssemblyName System.Drawing
function Cor($h) { [Drawing.ColorTranslator]::FromHtml($h) }

function Desenhar([int]$n, [bool]$gravando) {
    $b = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.ScaleTransform($n / 256.0, $n / 256.0)

    $fundo = New-Object Drawing.Drawing2D.GraphicsPath
    $d = 116
    $fundo.AddArc(4, 4, $d, $d, 180, 90); $fundo.AddArc(252 - $d, 4, $d, $d, 270, 90)
    $fundo.AddArc(252 - $d, 252 - $d, $d, $d, 0, 90); $fundo.AddArc(4, 252 - $d, $d, $d, 90, 90); $fundo.CloseFigure()
    $grad = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Point 0, 0), (New-Object Drawing.Point 256, 256), (Cor '#8B6CFF'), (Cor '#231B5E')
    $g.FillPath($grad, $fundo)

    # pena
    $pena = New-Object Drawing.Drawing2D.GraphicsPath
    $pena.AddBezier(212, 36, 130, 40, 72, 92, 70, 168)
    $pena.AddBezier(70, 168, 92, 158, 100, 160, 108, 164)
    $pena.AddBezier(108, 164, 170, 150, 210, 100, 212, 36)
    $g.FillPath([Drawing.Brushes]::White, $pena)
    $risco = New-Object Drawing.Pen (Cor '#5A45C8'), 9
    $risco.StartCap = 'Round'; $risco.EndCap = 'Round'
    $g.DrawBezier($risco, 188, 62, 140, 92, 100, 132, 76, 176)
    $haste = New-Object Drawing.Pen ([Drawing.Color]::White), 12
    $haste.StartCap = 'Round'; $haste.EndCap = 'Round'
    $g.DrawLine($haste, 76, 176, 48, 216)

    # onda sonora saindo da ponta
    $onda = New-Object Drawing.Pen (Cor '#FFC15E'), 15
    $onda.StartCap = 'Round'; $onda.EndCap = 'Round'
    $x = 90
    foreach ($h in 10, 26, 50, 30, 62, 34, 14) { $g.DrawLine($onda, $x, 206 - $h / 2, $x, 206 + $h / 2); $x += 22 }

    if ($gravando) {
        $g.FillEllipse([Drawing.Brushes]::White, 142, 0, 114, 114)
        $g.FillEllipse((New-Object Drawing.SolidBrush (Cor '#FF3B55')), 154, 12, 90, 90)
    }
    $g.Dispose()
    $b
}

function Salvar-Ico($arquivo, [bool]$gravando) {
    $tamanhos = 16, 20, 24, 32, 40, 48, 64, 128, 256
    $pngs = foreach ($n in $tamanhos) {
        $b = Desenhar $n $gravando
        $m = New-Object IO.MemoryStream
        $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
        , $m.ToArray()
    }
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($arquivo))
    $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$tamanhos.Count)
    $pos = 6 + 16 * $tamanhos.Count
    for ($i = 0; $i -lt $tamanhos.Count; $i++) {
        $lado = [byte]($tamanhos[$i] % 256)
        $w.Write($lado); $w.Write($lado); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$pngs[$i].Length); $w.Write([int]$pos)
        $pos += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $w.Write([byte[]]$p) }
    $w.Close()
}

Salvar-Ico "$PSScriptRoot\dito.ico" $false
Salvar-Ico "$PSScriptRoot\gravando.ico" $true
(Desenhar 256 $false).Save("$PSScriptRoot\dito.png", [Drawing.Imaging.ImageFormat]::Png)
