#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$check = Join-Path $PSScriptRoot 'check-release-plan.ps1'
$docs = Join-Path ([IO.Path]::GetTempPath()) ('mxui-release-plan-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force (Join-Path $docs 'versions'), (Join-Path $docs 'review') | Out-Null
$passed = 0
function Run([string]$Name, [string[]]$Plan, [string[]]$Open, [switch]$Freeze, [string]$Expected) {
    Set-Content -LiteralPath (Join-Path $docs 'versions/t.md') $Plan
    Set-Content -LiteralPath (Join-Path $docs 'review/open-items.md') $Open
    $message = ''
    try { & $check -Version t -DocsDirectory $docs -Freeze:$Freeze 6> $null } catch { $message = $_.Exception.Message }
    if ($Expected ? $message -notlike "*$Expected*" : $message) { throw "$Name gave: $message" }
    $script:passed++
}
try {
    $row = '| C1 | 关闭窗口时出错 | P1 |'; $done = '| C1 | 关闭窗口时出错 | P1 · **关闭**（用户 2026-01-01） |'
    Run 'listed open item' '| C1 | x | 未开始 |' $row
    Run 'forgotten open item' '| C2 | x | 未开始 |' $row -Expected 'C1 is open but not in the release file'
    Run 'unknown state' '| C1 | x | 差不多 |' $row -Expected 'unknown state'
    Run 'listed twice' '| C1 | x | 未开始 |', '| C1 | x | 未开始 |' $row -Expected 'listed twice'
    Run 'completed but open' '| C1 | x | 完成 |' $row -Expected 'still open'
    Run 'closed but unfinished' '| C1 | x | 待合入 |' $done -Expected 'is closed in open-items.md'
    Run 'freeze with completed item' '| C1 | x | 完成 |' $done -Freeze
    Run 'freeze with unfinished item' '| C1 | x | 进行中 |' $row -Freeze -Expected 'C1 has no conclusion'
    Run 'freeze with agreed deferral' '| C1 | 用户 2026-01-02 同意 | 改期 |' $row -Freeze
    Run 'freeze with silent deferral' '| C1 | x | 改期 |' $row -Freeze -Expected 'C1 has no conclusion'
    foreach ($form in '**已关闭（2026-01-01）**', '**已合入，关闭**', '**按评估关闭（用户 2026-01-01）**') {
        Run "closing form $form" '| C1 | x | 完成 |' "| C1 | t | $form |"
    }
} finally { Remove-Item -LiteralPath $docs -Recurse -Force }
Write-Host "PASS $passed release plan checks"
