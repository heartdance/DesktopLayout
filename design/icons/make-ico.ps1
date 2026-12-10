# Assembles a multi-size AppIcon.ico from the rendered PNGs.
#
# Entries are classic 32-bit BGRA DIBs (not PNG-compressed), which is what the
# .NET SDK embeds as the executable's RT_GROUP_ICON resource and what Explorer
# reliably renders for a .exe file icon.
#
#   powershell -File make-ico.ps1 -SourceDir .\ico -Out ..\..\Assets\AppIcon.ico

param(
  [Parameter(Mandatory = $true)][string]$SourceDir,
  [Parameter(Mandatory = $true)][string]$Out
)

Add-Type -AssemblyName System.Drawing

function Get-DibBytes([System.Drawing.Bitmap]$bmp) {
  $w = $bmp.Width
  $h = $bmp.Height
  $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
  $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $stride = [Math]::Abs($data.Stride)
  $buf = New-Object byte[] ($stride * $h)
  [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $buf, 0, $buf.Length)
  $bmp.UnlockBits($data)

  # LockBits hands back top-down BGRA; a DIB wants bottom-up BGRA.
  $xor = New-Object byte[] ($stride * $h)
  for ($row = 0; $row -lt $h; $row++) {
    $src = $row * $stride
    $dst = ($h - 1 - $row) * $stride
    [Array]::Copy($buf, $src, $xor, $dst, $stride)
  }

  # 1bpp AND mask, rows padded to 4 bytes. Alpha carries the shape, so it is all zero.
  $maskStride = [int]([Math]::Ceiling($w / 32.0) * 4)
  $and = New-Object byte[] ($maskStride * $h)

  return , @($xor, $and)
}

$sizes = Get-ChildItem -Path $SourceDir -Filter *.png |
  Where-Object { $_.BaseName -match '^\d+$' } |
  Sort-Object { [int]$_.BaseName }

if (-not $sizes) { throw "No numbered PNGs in $SourceDir" }

$entries = foreach ($file in $sizes) {
  $bmp = New-Object System.Drawing.Bitmap $file.FullName
  $dib = Get-DibBytes $bmp
  $size = $bmp.Width
  if ($bmp.Height -ne $size) { $bmp.Dispose(); throw "$($file.Name) is not square" }
  $bmp.Dispose()

  $bih = New-Object byte[] 40
  $bw = [BitConverter]::GetBytes([int32]$size)
  $bh = [BitConverter]::GetBytes([int32]($size * 2))
  $planes = [BitConverter]::GetBytes([int16]1)
  $bpp = [BitConverter]::GetBytes([int16]32)
  $imgSize = [BitConverter]::GetBytes([int32]($dib[0].Length + $dib[1].Length))
  [Array]::Copy([BitConverter]::GetBytes([int32]40), 0, $bih, 0, 4)
  [Array]::Copy($bw, 0, $bih, 4, 4)
  [Array]::Copy($bh, 0, $bih, 8, 4)
  [Array]::Copy($planes, 0, $bih, 12, 2)
  [Array]::Copy($bpp, 0, $bih, 14, 2)
  [Array]::Copy($imgSize, 0, $bih, 20, 4)

  # One image record: BITMAPINFOHEADER + XOR bits + AND mask, as a single byte[].
  $image = New-Object byte[] ($bih.Length + $dib[0].Length + $dib[1].Length)
  [Array]::Copy($bih, 0, $image, 0, $bih.Length)
  [Array]::Copy($dib[0], 0, $image, $bih.Length, $dib[0].Length)
  [Array]::Copy($dib[1], 0, $image, ($bih.Length + $dib[0].Length), $dib[1].Length)

  [pscustomobject]@{
    Size  = $size
    Image = $image
  }
}

$headerSize = 6 + 16 * $entries.Count
$dir = New-Object byte[] (16 * $entries.Count)
$body = New-Object System.IO.MemoryStream
$dataOffset = $headerSize
$index = 0

foreach ($e in $entries) {
  $i = $index * 16
  $dim = if ($e.Size -ge 256) { 0 } else { $e.Size }   # 0 is how 256px is spelled in an ICO
  $dir[$i + 0] = [byte]$dim                            # width
  $dir[$i + 1] = [byte]$dim                            # height
  $dir[$i + 2] = 0                                     # palette colours
  $dir[$i + 3] = 0                                     # reserved
  [Array]::Copy([BitConverter]::GetBytes([int16]1), 0, $dir, $i + 4, 2)              # planes
  [Array]::Copy([BitConverter]::GetBytes([int16]32), 0, $dir, $i + 6, 2)             # bpp
  [Array]::Copy([BitConverter]::GetBytes([int32]$e.Image.Length), 0, $dir, $i + 8, 4)
  [Array]::Copy([BitConverter]::GetBytes([int32]$dataOffset), 0, $dir, $i + 12, 4)
  $dataOffset += $e.Image.Length
  $body.Write($e.Image, 0, $e.Image.Length)
  $index++
}

$header = New-Object byte[] 6
[Array]::Copy([BitConverter]::GetBytes([int16]0), 0, $header, 0, 2)   # reserved
[Array]::Copy([BitConverter]::GetBytes([int16]1), 0, $header, 2, 2)   # type: icon
[Array]::Copy([BitConverter]::GetBytes([int16]$entries.Count), 0, $header, 4, 2)

$outFull = [IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($outFull)) | Out-Null
$fs = [IO.File]::Create($outFull)
$fs.Write($header, 0, $header.Length)
$fs.Write($dir, 0, $dir.Length)
$body.WriteTo($fs)
$bytes = $fs.Length
$fs.Close()

"  AppIcon.ico  <- $($entries.Size -join ', ') px  ($([int]($bytes / 1KB)) KB)"
