# Проверка на живой Windows: Ledge.exe запускается, не падает, полка выезжает
# от грани, лента открывается по Ctrl+Alt+V, вторая копия сменяет первую,
# окно разметки открывается. Снимки экрана печатаются в лог base64-кусками
# между метками ===SHOT имя=== и ===END===, чтобы их можно было достать из лога.
#
#   powershell -ExecutionPolicy Bypass -File tools\smoke.ps1 -Exe dist\Ledge.exe

param(
    [Parameter(Mandatory)] [string]$Exe,
    [string]$Out = (Join-Path $env:TEMP 'ledge-smoke'),
    [switch]$NoShots
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$Exe = (Resolve-Path $Exe).Path
$data = Join-Path $env:LOCALAPPDATA 'Ledge'
$log = Join-Path $data 'ledge.log'
$work = $Out
New-Item -ItemType Directory -Force $work | Out-Null
$failed = New-Object System.Collections.Generic.List[string]

function Fail([string]$why) {
    Write-Host "::error::$why"
    $failed.Add($why)
}

function Shot([string]$name) {
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $g.Dispose()
    $png = Join-Path $work "$name.png"
    $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    if (-not $NoShots) {
        $scale = [Math]::Min(1.0, 1280.0 / $b.Width)
        $small = New-Object System.Drawing.Bitmap $bmp, ([int]($b.Width * $scale)), ([int]($b.Height * $scale))
        $jpeg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
        $p = New-Object System.Drawing.Imaging.EncoderParameters 1
        $p.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 72L
        $ms = New-Object System.IO.MemoryStream
        $small.Save($ms, $jpeg, $p)
        $small.Dispose()
        $s = [Convert]::ToBase64String($ms.ToArray())
        Write-Host "===SHOT $name==="
        for ($i = 0; $i -lt $s.Length; $i += 4000) {
            Write-Host $s.Substring($i, [Math]::Min(4000, $s.Length - $i))
        }
        Write-Host '===END==='
    }
    $bmp.Dispose()
    return $png
}

function Ledge { Get-Process Ledge -ErrorAction SilentlyContinue }

Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class SmokeWin {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    struct RECT { public int L, T, R, B; }
    // Видимые окна процесса, что хоть краем на экране: "hwnd WxH".
    public static List<string> Visible(int pid, int sw, int sh) {
        var list = new List<string>();
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            RECT r;
            if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out r)
                && r.R - r.L > 40 && r.B - r.T > 40 && r.R > 0 && r.B > 0 && r.L < sw && r.T < sh)
                list.Add(h.ToInt64() + " " + (r.R - r.L) + "x" + (r.B - r.T) + " @" + r.L + "," + r.T);
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
'@

# Чистый первый запуск, как у нового человека.
Get-Process Ledge -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue

$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
Write-Host "экран: $($screen.Width)x$($screen.Height)"
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int]($screen.Width / 2)), ([int]($screen.Height / 2))

Write-Host '→ первый запуск'
$first = Start-Process $Exe -PassThru
Start-Sleep 8
if ($first.HasExited) { Fail "Ledge.exe закрылся сразу после запуска (код $($first.ExitCode))" }

Write-Host '→ буфер обмена: текст и файл'
Set-Clipboard -Value 'Привет с полки — проверка буфера обмена'
Start-Sleep 2
$note = Join-Path $work 'заметка.txt'
Set-Content -Path $note -Value 'Файл для полки' -Encoding UTF8
Set-Clipboard -Path $note
Start-Sleep 2

Write-Host '→ курсор к левой грани'
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point 0, ([int]($screen.Height / 2))
Start-Sleep 2
$edge = Shot 'shelf'
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int]($screen.Width / 2)), ([int]($screen.Height / 2))
Start-Sleep 1

Write-Host '→ лента по Ctrl+Alt+V'
$before = [SmokeWin]::Visible($first.Id, $screen.Width, $screen.Height)
Write-Host "окна до: $($before -join '; ')"
[System.Windows.Forms.SendKeys]::SendWait('^%v')
Start-Sleep 2
$after = [SmokeWin]::Visible($first.Id, $screen.Width, $screen.Height)
Write-Host "окна после: $($after -join '; ')"
Shot 'wide' | Out-Null
$new = @($after | Where-Object { $before -notcontains $_ })
if ($new.Count -eq 0) { Fail 'лента не открылась по Ctrl+Alt+V' }
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Start-Sleep 1
$closed = [SmokeWin]::Visible($first.Id, $screen.Width, $screen.Height)
if (@($closed | Where-Object { $new -contains $_ }).Count) { Fail 'лента не закрылась по Esc' }
if ($first.HasExited) { Fail "Ledge.exe упал во время проверки (код $($first.ExitCode))" }

Write-Host '→ вторая копия сменяет первую и открывает разметку'
$env:LEDGE_MARKUP = $edge
$second = Start-Process $Exe -PassThru
Remove-Item Env:LEDGE_MARKUP
if (-not $first.WaitForExit(8000)) { Fail 'первая копия не уступила место второй' }
Start-Sleep 5
Shot 'markup' | Out-Null
if ($second.HasExited) { Fail "вторая копия закрылась (код $($second.ExitCode))" }
if (@(Ledge).Count -ne 1) { Fail "работает копий: $(@(Ledge).Count), должна одна" }

Ledge | Stop-Process -Force
Start-Sleep 1

Write-Host '→ журнал'
if (Test-Path $log) {
    $text = Get-Content $log -Raw -Encoding UTF8
    Write-Host $text
    if ($text -match 'сбой:') { Fail 'в журнале есть сбой' }
    if ($text -notmatch 'старт') { Fail 'в журнале нет записи о старте' }
} else {
    Fail "журнала нет: $log"
}

$items = Join-Path $data 'items.json'
if (Test-Path $items) {
    $n = ([regex]::Matches((Get-Content $items -Raw), '"id"', 'IgnoreCase')).Count
    Write-Host "на полке вещей: $n"
    if ($n -lt 2) { Fail "из буфера на полку попало вещей: $n, ждали 2" }
}

if ($failed.Count) {
    Write-Host "НЕ ПРОШЛО: $($failed.Count)"
    exit 1
}
Write-Host 'всё работает'
