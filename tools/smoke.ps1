<#
.SYNOPSIS
  무인 실기 점검: 게임을 띄워 커스텀 곡과 공식 곡을 자동으로 플레이해 보고 PASS/FAIL을 알려 줍니다.

.DESCRIPTION
  게임이 업데이트되면 "빌드는 되는데 게임 안에서만 깨지는" 일이 생깁니다. 이 스크립트 하나로 한 바퀴를 확인합니다.
    1. config.txt의 SmokeTest를 1로 바꿉니다(끝나면 원래 값으로 되돌림).
    2. 게임을 실행합니다(Steam 라이브러리 안이면 Steam으로, 독립 사본이거나 SteamAppId가 비어 있으면 exe로).
    3. MelonLoader 로그에서 [SmokeTest] PASS/FAIL을 기다립니다.
    4. 이 스크립트가 띄운 게임만 닫습니다.
  켜져 있는 동안 게임 소리는 꺼지고, 오프라인 모드로 돌아 서버로는 아무것도 가지 않습니다.
  게임 창은 다른 창 뒤에서 돌기 때문에 그동안 PC를 써도 됩니다(-Front를 붙이면 앞에 둡니다). 게임 창은 만지지 마세요.

  종료 코드: 0 = PASS, 1 = FAIL, 2 = 시간 초과, 3 = 게임이 중간에 꺼짐, 4 = 시작하지 못함

.EXAMPLE
  .\tools\smoke.ps1
  .\tools\smoke.ps1 -KeepOpen
#>
[CmdletBinding()]
param(
    [string]$GameDir = 'H:\steam\steamapps\common\PLATiNA LAB',
    [string]$ExeName = 'PLATiNA LAB.exe',
    [string]$SteamAppId = '',          # 점검은 오프라인 모드라 Steam 없이 exe로 바로 켠다 (Steam으로 켜려면 3430470)
    [string]$Config = 'SaveCustomKey\config.txt',
    [int]$TimeoutSec = 480,
    [switch]$KeepOpen,
    [switch]$Front
)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $GameDir $ExeName
$configPath = Join-Path $GameDir $Config
$logPath = Join-Path $GameDir 'MelonLoader\Latest.log'
$latin1 = [Text.Encoding]::GetEncoding(28591)   # 바이트를 그대로 왕복시켜 UTF-8·CP949 어느 쪽 설정 파일도 깨지 않게 한다

function Read-LogText {
    if (-not (Test-Path -LiteralPath $logPath)) { return '' }
    $fs = [IO.File]::Open($logPath, 'Open', 'Read', 'ReadWrite,Delete')
    try { return (New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)).ReadToEnd() } finally { $fs.Dispose() }
}

function Get-GameProcess {
    Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($ExeName)) -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $exe } | Select-Object -First 1
}

# SmokeTest 줄의 값만 바꾼다. 줄이 없으면 끝에 붙이고, 되돌릴 때는 붙인 줄을 다시 뺀다.
function Set-SmokeFlag([string]$value) {
    $text = $latin1.GetString([IO.File]::ReadAllBytes($configPath))
    $pattern = '(?im)^([ \t]*SmokeTest[ \t]*=[ \t]*)[^\r\n]*'
    $m = [regex]::Match($text, $pattern)
    if ($value -eq '') { $text = [regex]::Replace($text, '(?im)^[ \t]*SmokeTest[ \t]*=[^\r\n]*(\r?\n|\z)', '') ; $old = '' }
    elseif ($m.Success) {
        $old = $m.Value.Substring($m.Groups[1].Length)
        $text = $text.Substring(0, $m.Index) + $m.Groups[1].Value + $value + $text.Substring($m.Index + $m.Length)
    }
    else {
        $old = ''
        if ($text.Length -gt 0 -and -not $text.EndsWith("`n")) { $text += "`r`n" }
        $text += "SmokeTest=$value`r`n"
    }
    [IO.File]::WriteAllBytes($configPath, $latin1.GetBytes($text))
    return $old
}

# 게임 창을 뒤로 보내고, 게임이 가져간 키보드 포커스를 쓰던 창에 돌려준다.
# 게임을 켜면 창이 맨 앞으로 나와서 사용자가 치던 글자나 클릭이 게임에 들어간다(점검도 엉뚱하게 넘어간다).
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class SmokeWindow {
    delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    static IntPtr s_work;   // 사용자가 마지막으로 쓰던 창

    static bool Ours(IntPtr h, uint game) {
        uint pid; GetWindowThreadProcessId(h, out pid);
        if (pid == game) return true;
        var sb = new StringBuilder(64); GetWindowText(h, sb, 64);
        return sb.ToString().StartsWith("MelonLoader v");   // 로더 콘솔은 다른 프로세스의 창일 수 있다
    }
    public static void Remember() { s_work = GetForegroundWindow(); }

    /// <summary>뒤로 보내고, 게임 화면 창(콘솔 말고)이 이미 떠 있으면 true.</summary>
    public static bool SendBehind(uint game) {
        bool shown = false;
        IntPtr fg = GetForegroundWindow();
        bool stolen = fg != IntPtr.Zero && Ours(fg, game);
        if (fg != IntPtr.Zero && !stolen) s_work = fg;
        EnumWindows(delegate(IntPtr h, IntPtr p) {
            if (!IsWindowVisible(h) || !Ours(h, game)) return true;
            var sb = new StringBuilder(64); GetClassName(h, sb, 64);
            if (sb.ToString() == "UnityWndClass") shown = true;
            SetWindowPos(h, (IntPtr)1, 0, 0, 0, 0, 0x13);   // HWND_BOTTOM, 위치·크기·활성은 그대로
            return true;
        }, IntPtr.Zero);
        if (stolen && s_work != IntPtr.Zero && IsWindow(s_work)) {
            uint pid, owner = GetWindowThreadProcessId(fg, out pid), me = GetCurrentThreadId();
            bool attached = owner != me && AttachThreadInput(me, owner, true);
            SetForegroundWindow(s_work);
            if (attached) AttachThreadInput(me, owner, false);
        }
        return shown;
    }
}
'@

if (-not (Test-Path -LiteralPath $exe)) { Write-Host "게임이 없습니다: $exe" -ForegroundColor Red; exit 4 }
if (-not (Test-Path -LiteralPath $configPath)) { Write-Host "설정 파일이 없습니다(모드로 한 번 실행한 뒤 다시): $configPath" -ForegroundColor Red; exit 4 }
if (Get-GameProcess) { Write-Host '게임이 이미 켜져 있습니다. 끈 뒤 다시 실행하세요.' -ForegroundColor Red; exit 4 }
$head = [IO.File]::ReadAllBytes($configPath)
if ($head.Length -ge 2 -and (($head[0] -eq 0xFF -and $head[1] -eq 0xFE) -or ($head[0] -eq 0xFE -and $head[1] -eq 0xFF))) {
    Write-Host 'config.txt가 UTF-16입니다. UTF-8로 저장하거나 SmokeTest=1을 직접 넣어 주세요.' -ForegroundColor Red; exit 4
}

$code = 2
$proc = $null
$started = Get-Date
$behindLeft = 5   # 화면 창이 뜬 뒤 5초까지만 되돌린다. 그 뒤에 앞으로 나오면 사용자가 직접 부른 것이다
[SmokeWindow]::Remember()
$oldFlag = Set-SmokeFlag '1'
try {
    if ($SteamAppId -and $GameDir -match '\\steamapps\\common\\') { Start-Process "steam://rungameid/$SteamAppId" }
    else { Start-Process -FilePath $exe -WorkingDirectory $GameDir }
    Write-Host "실행: $GameDir (최대 ${TimeoutSec}초)"

    $deadline = $started.AddSeconds($TimeoutSec)
    $shown = 0
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 1000
        if (-not $proc) {
            $proc = Get-GameProcess
            if (-not $proc -and ((Get-Date) - $started).TotalSeconds -gt 120) { Write-Host '2분 안에 게임이 켜지지 않았습니다.' -ForegroundColor Red; $code = 4; break }
            continue
        }
        if (-not $Front -and $behindLeft -gt 0 -and -not $proc.HasExited -and [SmokeWindow]::SendBehind([uint32]$proc.Id)) { $behindLeft-- }
        # 지난 실행의 로그를 읽지 않게, 이번에 새로 쓰인 로그만 본다
        if ((Test-Path -LiteralPath $logPath) -and (Get-Item -LiteralPath $logPath).LastWriteTime -gt $started) {
            $lines = @((Read-LogText) -split "`r?`n" | Where-Object { $_ -match '\[SmokeTest\]' })
            for (; $shown -lt $lines.Count; $shown++) { Write-Host ($lines[$shown] -replace '^\[([\d:]+)\.\d+\] (?:\[(?:WARNING|ERROR)\] )?\[[^\]]+\] ', '$1 ') }
            if ($lines -match '\[SmokeTest\] PASS') { $code = 0; break }
            if ($lines -match '\[SmokeTest\] FAIL') { $code = 1; break }
        }
        if ($proc.HasExited) { Write-Host '게임이 결과를 남기기 전에 꺼졌습니다.' -ForegroundColor Red; $code = 3; break }
    }
    # 합격이어도 로그에 오류가 남았으면 함께 보여 준다(화면은 넘어가지만 기능 하나가 빠진 경우를 놓치지 않게)
    $errors = @((Read-LogText) -split "`r?`n" | Where-Object { $_ -match '\[ERROR\]|Exception' -and $_ -notmatch '\[SmokeTest\]' })
    if ($errors.Count -gt 0) {
        Write-Host "--- 오류 줄 $($errors.Count)개 (앞 5개)" -ForegroundColor Yellow
        $errors | Select-Object -First 5 | ForEach-Object { Write-Host $_ }
    }
    if ($code -ge 2) {
        Write-Host '--- 로그 마지막 부분'
        (Read-LogText) -split "`r?`n" | Where-Object { $_ } | Select-Object -Last 15 | ForEach-Object { Write-Host $_ }
    }
}
finally {
    if ($proc -and -not $KeepOpen -and -not $proc.HasExited) {
        [void]$proc.CloseMainWindow()
        if (-not $proc.WaitForExit(10000)) { Stop-Process -Id $proc.Id -Force -Confirm:$false }
    }
    [void](Set-SmokeFlag $oldFlag)
}
$result = @('PASS', 'FAIL', '시간 초과', '게임이 꺼짐', '시작 실패')[$code]
Write-Host ("결과: $result ({0:0}초)" -f ((Get-Date) - $started).TotalSeconds) -ForegroundColor $(if ($code -eq 0) { 'Green' } else { 'Red' })
exit $code
