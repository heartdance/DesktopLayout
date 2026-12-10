<#
  Builds every icon asset in Assets/ from the vectors defined below.

    powershell -File design\icons\build.ps1

  Rasterising uses headless Chrome/Edge (guaranteed on Windows without extra
  installs), and Assets\AppIcon.ico is assembled by make-ico.ps1. Each target is
  rendered straight from vector at its final pixel size, so nothing is resampled
  from a larger PNG. Re-run this after changing the artwork.

  Concept: a "bento" layout diagram - one tall block plus two stacked blocks, the
  bottom-right one lifted in accent colour, i.e. an icon being placed into its
  slot. Reads as "desktop layout" at 16px and still looks deliberate at 256px.
#>

param([string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path)

$ErrorActionPreference = 'Stop'

$Palette = [ordered]@{
  bgTop       = '#31549B'
  bgMid       = '#1B2E57'
  bgBottom    = '#0B1220'
  accentTop   = '#FFD166'
  accentBottom = '#F59300'
}

# The mark, authored in a 512x512 space centred on 256,256.
$Marks = [ordered]@{
  # Full detail: airy grid, lifted accent block.
  roomy   = @{ box = 300; gap = 24; radius = 32; secondary = 0.55; shadow = $true }
  # 24-64px: bigger mark, wider gaps, flat surfaces so gaps survive antialiasing.
  compact = @{ box = 344; gap = 30; radius = 44; secondary = 0.62; shadow = $false }
  # 16-20px: gaps must survive at ~1px, so the grid opens up and the secondary
  # block brightens to stay a separate shape rather than merging with the tile.
  micro   = @{ box = 376; gap = 38; radius = 40; secondary = 0.80; shadow = $false }
}

# tile  = rounded square with a transparent margin (taskbar, .ico, splash)
# plate = full-bleed square (Start tiles, which the shell masks itself)
$Variants = [ordered]@{
  tile     = @{ canvas = @(512, 512); surface = @{ kind = 'tile'; radius = 96; margin = 12 }; mark = 'roomy' }
  plate    = @{ canvas = @(512, 512); surface = @{ kind = 'plate'; radius = 0 }; mark = 'roomy' }
  compact  = @{ canvas = @(512, 512); surface = @{ kind = 'tile'; radius = 104; margin = 10 }; mark = 'compact' }
  # 16-20px: no rim highlight, which would only be a 1px smear at that size.
  micro    = @{ canvas = @(512, 512); surface = @{ kind = 'tile'; radius = 112; margin = 8; rim = $false }; mark = 'micro' }
  wide     = @{ canvas = @(620, 300); surface = @{ kind = 'plate'; radius = 0 }; mark = 'roomy' }
  # SplashScreen: transparent canvas, tile kept inside the central half.
  splash   = @{ canvas = @(1240, 600); surface = @{ kind = 'tile'; radius = 62; margin = 150 }; mark = 'roomy' }
}

# The files the csproj and Package.appxmanifest already reference, at the exact
# pixel size their name promises.
$Targets = @(
  @{ out = 'Assets\Square44x44Logo.scale-200.png'; variant = 'tile'; w = 88; h = 88 }
  @{ out = 'Assets\LockScreenLogo.scale-200.png'; variant = 'tile'; w = 88; h = 88 }
  @{ out = 'Assets\Square44x44Logo.targetsize-24_altform-unplated.png'; variant = 'compact'; w = 24; h = 24 }
  @{ out = 'Assets\Square44x44Logo.targetsize-48_altform-lightunplated.png'; variant = 'compact'; w = 48; h = 48 }
  @{ out = 'Assets\Square150x150Logo.scale-200.png'; variant = 'plate'; w = 300; h = 300 }
  @{ out = 'Assets\Wide310x150Logo.scale-200.png'; variant = 'wide'; w = 620; h = 300 }
  @{ out = 'Assets\SplashScreen.scale-200.png'; variant = 'splash'; w = 1240; h = 600 }
  @{ out = 'Assets\StoreLogo.png'; variant = 'tile'; w = 50; h = 50 }
)

# Sizes packed into AppIcon.ico: 16/20/24/32/40/48/64 cover the title bar, taskbar,
# tray and Explorer; 256 covers everything larger.
$IcoSizes = @(16, 20, 24, 32, 40, 48, 64, 256)

function Get-Defs($m) {
  $shadow = ''
  if ($m.shadow) {
    $shadow = @"

    <filter id="lift" x="-60%" y="-60%" width="220%" height="220%">
      <feDropShadow dx="0" dy="10" stdDeviation="12" flood-color="#04070F" flood-opacity="0.38"/>
    </filter>
"@
  }
  return @"

    <linearGradient id="bg" x1="0.05" y1="0" x2="0.9" y2="1">
      <stop offset="0" stop-color="$($Palette.bgTop)"/>
      <stop offset="0.52" stop-color="$($Palette.bgMid)"/>
      <stop offset="1" stop-color="$($Palette.bgBottom)"/>
    </linearGradient>
    <linearGradient id="accent" x1="0.1" y1="0" x2="0.95" y2="1">
      <stop offset="0" stop-color="$($Palette.accentTop)"/>
      <stop offset="1" stop-color="$($Palette.accentBottom)"/>
    </linearGradient>
    <radialGradient id="sheen" cx="0.24" cy="0.1" r="0.85">
      <stop offset="0" stop-color="#FFFFFF" stop-opacity="0.16"/>
      <stop offset="1" stop-color="#FFFFFF" stop-opacity="0"/>
    </radialGradient>$shadow
"@.TrimEnd()
}

# Tall block left, two stacked blocks right, accent on the bottom-right slot.
function Get-MarkShapes($m) {
  $x = (512 - $m.box) / 2
  $y = $x
  $colW = [Math]::Round($m.box * 0.465, 0)
  $rightX = $x + $colW + $m.gap
  $rightW = $x + $m.box - $rightX
  $topH = [Math]::Round(($m.box - $m.gap) / 2, 0)
  $bottomY = $y + $topH + $m.gap
  $bottomH = $y + $m.box - $bottomY
  $filter = if ($m.shadow) { ' filter="url(#lift)"' } else { '' }

  return @"

    <rect x="$x" y="$y" width="$colW" height="$($m.box)" rx="$($m.radius)" fill="#FFFFFF" fill-opacity="0.94"/>
    <rect x="$rightX" y="$y" width="$rightW" height="$topH" rx="$($m.radius)" fill="#FFFFFF" fill-opacity="$($m.secondary)"/>
    <rect x="$rightX" y="$bottomY" width="$rightW" height="$bottomH" rx="$($m.radius)" fill="url(#accent)"$filter/>
"@.TrimEnd()
}

function Get-SurfaceRect($kind, $w, $h, $radius, $margin) {
  if ($kind -eq 'plate') {
    return @{ x = 0; y = 0; w = $w; h = $h; r = $radius }
  }
  $side = [Math]::Min($w, $h) - $margin * 2
  return @{ x = ($w - $side) / 2; y = ($h - $side) / 2; w = $side; h = $side; r = $radius }
}

function New-IconSvg([string]$name, [int]$targetW = 0, [int]$targetH = 0) {
  if (-not $Variants.Contains($name)) { throw "unknown icon variant '$name'" }
  $v = $Variants[$name]
  $w = $v.canvas[0]; $h = $v.canvas[1]
  # The canvas is authored at a fixed size; the emitted width/height are the pixels we
  # rasterise to, with the viewBox doing the scaling — vector all the way down.
  if (-not $targetW) { $targetW = $w }
  if (-not $targetH) { $targetH = [Math]::Round($targetW * $h / $w) }
  $margin = 0
  if ($v.surface.ContainsKey('margin')) { $margin = $v.surface.margin }
  $s = Get-SurfaceRect $v.surface.kind $w $h $v.surface.radius $margin
  $m = $Marks[$v.mark]
  $scale = [Math]::Min($s.w, $s.h) / 512
  $stroke = [Math]::Max(1, [Math]::Round($s.w * 0.004, 2))
  $rim = [Math]::Max(0, $s.r - $stroke / 2)
  $tx = $s.x + $s.w / 2 - 256 * $scale
  $ty = $s.y + $s.h / 2 - 256 * $scale
  $rimRect = ''
  if (-not $v.surface.ContainsKey('rim') -or $v.surface.rim) {
    $rimRect = "`n  <rect x=`"$($s.x + $stroke / 2)`" y=`"$($s.y + $stroke / 2)`" width=`"$($s.w - $stroke)`" height=`"$($s.h - $stroke)`" rx=`"$rim`" fill=`"none`" stroke=`"#FFFFFF`" stroke-opacity=`"0.18`" stroke-width=`"$stroke`"/>"
  }

  return @"
<svg xmlns="http://www.w3.org/2000/svg" width="$targetW" height="$targetH" viewBox="0 0 $w $h">
  <defs>$(Get-Defs $m)
  </defs>
  <rect x="$($s.x)" y="$($s.y)" width="$($s.w)" height="$($s.h)" rx="$($s.r)" fill="url(#bg)"/>
  <rect x="$($s.x)" y="$($s.y)" width="$($s.w)" height="$($s.h)" rx="$($s.r)" fill="url(#sheen)"/>$rimRect
  <g transform="translate($tx $ty) scale($([Math]::Round($scale, 5)))">$(Get-MarkShapes $m)
  </g>
</svg>
"@
}

function Find-Browser {
  $candidates = @($env:CHROME_PATH,
    'C:\Program Files\Google\Chrome\Application\chrome.exe',
    'C:\Program Files (x86)\Google\Chrome\Application\chrome.exe',
    'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',
    'C:\Program Files\Microsoft\Edge\Application\msedge.exe')
  foreach ($c in $candidates) {
    if ($c -and (Test-Path -LiteralPath $c)) { return $c }
  }
  throw 'No Chrome/Edge found. Set CHROME_PATH to the browser executable.'
}

function Render-Png($browser, [string]$markup, [int]$w, [int]$h, [string]$outPath, [string]$htmlPath, [string]$profileDir) {
  $page = @"
<!doctype html><meta charset="utf-8"><style>
  html,body{margin:0;padding:0;background:transparent;overflow:hidden}
  svg{display:block}
</style>$markup
"@
  [IO.File]::WriteAllText($htmlPath, $page)
  # Chrome reports "N bytes written to file ..." on stderr, which $ErrorActionPreference
  # = Stop would turn into a terminating error, so mute it and verify the file instead.
  $eap = $ErrorActionPreference
  $ErrorActionPreference = 'Continue'
  try {
    # Everything the build needs is on disk: no installs, no CDN, no network. The
    # --disable-* flags keep the browser from phoning home so a render still succeeds
    # with no connection at all.
    & $browser --headless=new "--user-data-dir=$profileDir" --no-first-run --no-default-browser-check `
      --disable-gpu --disable-extensions --hide-scrollbars --force-device-scale-factor=1 `
      --disable-background-networking --disable-component-update --disable-domain-reliability `
      --disable-sync --disable-client-side-phishing-detection --disable-breakpad --no-service-autorun `
      --disable-features=OptimizationHints,MediaRouter,Translate,NetworkTime `
      --default-background-color=00000000 "--window-size=$w,$h" "--screenshot=$outPath" `
      "file:///$($htmlPath.Replace('\', '/'))" 2>$null | Out-Null
  } finally {
    $ErrorActionPreference = $eap
  }
  if (-not (Test-Path -LiteralPath $outPath)) { throw "render failed for $outPath" }
}

$svgDir = Join-Path $PSScriptRoot 'svg'
$tmpDir = Join-Path $PSScriptRoot '.render'
$icoDir = Join-Path $PSScriptRoot 'ico'
$browser = Find-Browser

foreach ($d in @($svgDir, $tmpDir)) {
  if (Test-Path $d) { Remove-Item $d -Recurse -Force }
  New-Item -ItemType Directory -Path $d | Out-Null
}
if (Test-Path $icoDir) { Remove-Item $icoDir -Recurse -Force }
New-Item -ItemType Directory -Path $icoDir | Out-Null

$profileDir = Join-Path $tmpDir 'profile'

foreach ($name in $Variants.Keys) {
  [IO.File]::WriteAllText((Join-Path $svgDir "$name.svg"), (New-IconSvg $name))
}

foreach ($t in $Targets) {
  $out = Join-Path $RepoRoot $t.out
  Render-Png $browser (New-IconSvg $t.variant $t.w $t.h) $t.w $t.h $out (Join-Path $tmpDir "$($t.variant)-$($t.w).html") $profileDir
  "  {0}  {1}x{2}  ({3})" -f $t.out, $t.w, $t.h, $t.variant
}

foreach ($s in $IcoSizes) {
  $variant = if ($s -le 20) { 'micro' } elseif ($s -le 64) { 'compact' } else { 'tile' }
  Render-Png $browser (New-IconSvg $variant $s $s) $s $s (Join-Path $icoDir "$s.png") (Join-Path $tmpDir "ico-$s.html") $profileDir
}
"  AppIcon.ico sources: $($IcoSizes -join ', ')"

& (Join-Path $PSScriptRoot 'make-ico.ps1') -SourceDir $icoDir -Out (Join-Path $RepoRoot 'Assets\AppIcon.ico')

# ---- proof sheet ------------------------------------------------------------
function DataUri([string]$p) {
  'data:image/png;base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($p))
}
$A = Join-Path $RepoRoot 'Assets'
$sheet = @{
  tile   = DataUri (Join-Path $A 'Square44x44Logo.scale-200.png')
  plate  = DataUri (Join-Path $A 'Square150x150Logo.scale-200.png')
  wide   = DataUri (Join-Path $A 'Wide310x150Logo.scale-200.png')
  splash = DataUri (Join-Path $A 'SplashScreen.scale-200.png')
  store  = DataUri (Join-Path $A 'StoreLogo.png')
  s24    = DataUri (Join-Path $A 'Square44x44Logo.targetsize-24_altform-unplated.png')
  s48    = DataUri (Join-Path $A 'Square44x44Logo.targetsize-48_altform-lightunplated.png')
}
$cells = ($IcoSizes | Where-Object { $_ -le 64 } | ForEach-Object {
  '<div class="cell"><img src="{0}" width="{1}" height="{1}"><span>{1}px</span></div>' -f (DataUri (Join-Path $icoDir "$_.png")), $_
}) -join ''

$preview = @"
<!doctype html><html><head><meta charset="utf-8"><title>DesktopLayout - icon sheet</title><style>
  :root{color-scheme:dark} body{margin:0;padding:28px;font:14px/1.5 "Segoe UI",system-ui,sans-serif;background:#14161c;color:#e8eaf0}
  h1{font-size:17px;font-weight:600;margin:0 0 4px} h2{font-size:12px;font-weight:600;letter-spacing:.06em;text-transform:uppercase;color:#9aa3b2;margin:26px 0 10px}
  p{color:#9aa3b2;margin:0 0 18px} .row{display:flex;gap:16px;flex-wrap:wrap;align-items:flex-end}
  .card{padding:16px;border-radius:12px;border:1px solid #2a2f3a;text-align:center} .card span{font-size:11px;color:#9aa3b2}
  .light{background:#f3f3f3} .dark{background:#1b1d23}
  .cell{display:flex;flex-direction:column;align-items:center;gap:8px} .cell span{font-size:11px;color:#8b93a3}
  .bar{display:flex;align-items:center;gap:14px;padding:10px 14px;border-radius:14px}
  .bar.light{background:#eaeaea} .bar.dark{background:#2b2b2b}
  .bar i{width:24px;height:24px;display:block;background-size:contain;background-repeat:no-repeat}
  .bar b{font-weight:400;font-size:13px} .bar.light b{color:#1b1b1b} .bar.dark b{color:#eaeaea}
  .bar em{margin-left:auto;font-style:normal;font-size:12px} .bar.light em{color:#8a8a8a} .bar.dark em{color:#8a8a8a}
</style></head><body>
  <h1>DesktopLayout - icon sheet</h1>
  <p>Bento layout mark: the accent block is the icon being placed into its slot.</p>
  <div class="row">
    <div class="card dark"><img src="$($sheet.tile)" width="88" height="88"><br><span>44x44 @2x</span></div>
    <div class="card dark"><img src="$($sheet.plate)" width="150" height="150"><br><span>Start tile 150</span></div>
    <div class="card dark"><img src="$($sheet.wide)" width="310" height="150"><br><span>Wide tile 310x150</span></div>
    <div class="card dark"><img src="$($sheet.store)" width="50" height="50"><br><span>Store logo</span></div>
  </div>
  <h2>Small sizes (AppIcon.ico)</h2>
  <div class="row">$cells</div>
  <h2>In context</h2>
  <div class="row">
    <div class="bar light"><i style="background-image:url($($sheet.s24))"></i><b>DesktopLayout</b><em>light title bar</em></div>
    <div class="bar dark"><i style="background-image:url($($sheet.s24))"></i><b>DesktopLayout</b><em>dark title bar</em></div>
    <div class="bar light"><i style="background-image:url($($sheet.s48));width:48px;height:48px"></i><b>48px light-unplated</b></div>
  </div>
  <h2>Splash</h2>
  <div class="card dark" style="padding:0;overflow:hidden"><img src="$($sheet.splash)" style="width:100%;display:block"></div>
</body></html>
"@
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'preview.html'), $preview)
Remove-Item $tmpDir -Recurse -Force
'  preview.html written'
