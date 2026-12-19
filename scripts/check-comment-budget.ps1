#Requires -Version 5.1
<#
.SYNOPSIS
文档注释预算门禁（注释规范 §2.5 硬性预算的可执行化）。

.DESCRIPTION
仅扫描发布库与 Tools 的生产源码（排除 bin/obj、Tests、Demos、*.g.cs），对文档注释施加以下规则：

  错误级（违反即失败）：
    C1 单成员文档块超过 25 行 —— 决策论证/变更记录的典型形态，应迁 ADR 或删除。
    C2 文档注释使用 <b> 强调标签 —— 强调不承载信息，只会把注释堆成方案文档。
    C3 文档注释出现内部追踪号（AM2-18、M6-HC-12、G9-02 等）—— ADR-nnn 引用不在此列。
    C4 文档注释出现变更叙事（历史勘误/教训/纠偏/过渡/现已/从未实现/评审修订 等）。

  告警级（只提示，不失败）：
    C5 单成员文档块超过 12 行。
    C6 文档注释内嵌代码（<c> 内含 (){}=; 等实现细节）—— 实现细节与私有符号会随代码腐化。

基线机制与 scripts/check-architecture-guards.ps1 一致：scripts/comment-budget-baseline.json
按「文件 × 规则」记录计数，仅对**超出基线的新增**判定失败；存量清理后计数下降会提示下调基线。

.PARAMETER UpdateBaseline
把当前扫描结果整体写为基线（存量整体豁免）。

.PARAMETER BaselinePath
基线路径，默认 scripts/comment-budget-baseline.json。

.PARAMETER Path
自定义扫描目录（可多个）。缺省为发布库 + Tools。

.PARAMETER SelfTest
对内置正/负样例断言规则本身正确，不扫描仓库。

.PARAMETER NoBaseline
忽略基线，按零容忍口径统计（用于验收「存量清零」）。

.PARAMETER Report
逐条输出全部违规（file:line rule 内容），用于生成清理清单。

.EXAMPLE
pwsh scripts/check-comment-budget.ps1
pwsh scripts/check-comment-budget.ps1 -UpdateBaseline
pwsh scripts/check-comment-budget.ps1 -SelfTest
pwsh scripts/check-comment-budget.ps1 -NoBaseline
#>
param(
    [switch]$UpdateBaseline,
    [string]$BaselinePath,
    [string[]]$Path,
    [switch]$SelfTest,
    [switch]$NoBaseline,
    [switch]$Report
)

$ErrorActionPreference = "Stop"

$script:RepoRoot = Split-Path -Parent $PSScriptRoot
$script:DefaultPaths = @(
    'Mud.HttpUtils', 'Mud.HttpUtils.Abstractions', 'Mud.HttpUtils.Attributes',
    'Mud.HttpUtils.Client', 'Mud.HttpUtils.CodeFixes', 'Mud.HttpUtils.Generator',
    'Mud.HttpUtils.Newtonsoft.Json', 'Mud.HttpUtils.OpenTelemetry',
    'Mud.HttpUtils.Redis', 'Mud.HttpUtils.Resilience', 'Mud.HttpUtils.Xml', 'Tools'
)

$script:DocLineRegex = [regex]'^\s*///'
$script:BoldRegex = [regex]'</?(b|strong)>'
# 内部追踪号：两段式编号（AM2-18 / M6-HC-12 的第二段 / CR-01 / P3-7）。
# 排除 ADR-003 这类合法引用，以及 UTF-8、AES-256、SHA-256 等标准术语（否则全仓会在术语上持续误报）。
$script:CodeNameRegex = [regex]'(?<![A-Za-z0-9_])(?!(?:ADR|UTF|AES|SHA|MD|TLS|HTTP|HMAC|RSA|ECDSA|RS|ES|HS|PS|BCL)-\d)[A-Z][A-Z0-9]{1,5}-[0-9]{1,3}(?![A-Za-z0-9_])'
$script:NarrativeRegex = [regex]'历史勘误|勘误|教训|纠偏|过渡期|过渡|现已|此前|从未实现|从未被调用|落地前|评审修订|不要认为|本轮|历史背景'
$script:InlineCodeRegex = [regex]'<c>[^<]*[(){}=;][^<]*</c>'

$script:RuleSeverity = @{ C1 = 'error'; C2 = 'error'; C3 = 'error'; C4 = 'error'; C5 = 'warn'; C6 = 'warn' }
$script:RuleText = @{
    C1 = '文档块 > 25 行（决策论证/变更记录应迁 ADR）'
    C2 = '文档注释使用 <b> 强调'
    C3 = '文档注释含内部追踪号'
    C4 = '文档注释含变更叙事'
    C5 = '文档正文（不含 param/returns）> 12 行'
    C6 = '文档注释内嵌实现级代码'
}

# 参数契约行（<param>/<typeparam>/<returns>/<exception>）逐项列举，不计入正文行数：
# 13 个参数的公开 API 天然需要 13 行，与"注释堆成方案文档"不是同一问题。
$script:ParamLineRegex = [regex]'^\s*///\s*<(param|typeparam|returns|exception)\b'

# 扫描一段源码行，返回违规项：@{Rule;Line;Text}
function Get-DocViolation {
    param([string[]]$Lines)

    $found = New-Object System.Collections.ArrayList
    $blockStart = 0
    $blockLen = 0
    $proseLen = 0

    $flush = {
        if ($proseLen -gt 25) {
            [void]$found.Add([pscustomobject]@{ Rule = 'C1'; Line = $blockStart + 1; Length = $proseLen; Text = '' })
        } elseif ($proseLen -gt 12) {
            [void]$found.Add([pscustomobject]@{ Rule = 'C5'; Line = $blockStart + 1; Length = $proseLen; Text = '' })
        }
    }

    for ($i = 0; $i -lt $Lines.Count; $i++) {
        $line = $Lines[$i]
        if ($script:DocLineRegex.IsMatch($line)) {
            if ($blockLen -eq 0) { $blockStart = $i }
            $blockLen++
            if (-not $script:ParamLineRegex.IsMatch($line)) { $proseLen++ }

            if ($script:BoldRegex.IsMatch($line)) {
                [void]$found.Add([pscustomobject]@{ Rule = 'C2'; Line = $i + 1; Length = 0; Text = $line.Trim() })
            }
            if ($script:CodeNameRegex.IsMatch($line)) {
                [void]$found.Add([pscustomobject]@{ Rule = 'C3'; Line = $i + 1; Length = 0; Text = $line.Trim() })
            }
            if ($script:NarrativeRegex.IsMatch($line)) {
                [void]$found.Add([pscustomobject]@{ Rule = 'C4'; Line = $i + 1; Length = 0; Text = $line.Trim() })
            }
            if ($script:InlineCodeRegex.IsMatch(($line -replace '&(lt|gt|amp|quot|apos);', ''))) {
                [void]$found.Add([pscustomobject]@{ Rule = 'C6'; Line = $i + 1; Length = 0; Text = $line.Trim() })
            }
        } else {
            if ($blockLen -gt 0) { & $flush }
            $blockLen = 0
            $proseLen = 0
        }
    }
    if ($blockLen -gt 0) { & $flush }

    return $found
}

# ---- 内置自检 ----
if ($SelfTest) {
    $sample = @(
        '/// <summary>',                    # 0
        '/// 二十行以上的块用于触发 C1。',      # 1
        '/// <b>加粗</b> 触发 C2。',          # 2
        '/// AM2-18 触发 C3；ADR-003 不触发。', # 3
        '/// UTF-8 / AES-256 / SHA-256 不触发 C3。', # 4
        '/// 历史勘误触发 C4。',               # 5
        '/// <c>Foo.Bar()</c> 触发 C6。',      # 6
        '/// <c>null</c> 不触发 C6。',         # 7
        '/// <c>List&lt;T&gt;</c> 不触发 C6（泛型实体）。', # 8
        '/// <summary>'                        # 9
    )
    $expectedRules = @('C2', 'C3', 'C4', 'C6')
    $result = Get-DocViolation -Lines $sample
    $actualRules = @($result | ForEach-Object { $_.Rule } | Sort-Object -Unique)
    $c3Lines = @($result | Where-Object { $_.Rule -eq 'C3' } | ForEach-Object { $_.Line })

    $long = @()
    for ($i = 0; $i -lt 26; $i++) { $long += '/// 行' }
    $longResult = Get-DocViolation -Lines ($long + @('public class X { }', '/// <summary>'))
    $longRules = @($longResult | ForEach-Object { $_.Rule } | Sort-Object -Unique)

    $short = @('/// <summary>', '/// 五行的干净块。', '/// </summary>', '/// <remarks>', '/// 两行说明。', '/// </remarks>')
    $shortResult = Get-DocViolation -Lines $short

    # 参数契约行不计入正文：13 个 param 的公开 API 不应被判为超长
    $paramHeavy = @('/// <summary>', '/// 说明。', '/// </summary>')
    for ($i = 0; $i -lt 15; $i++) { $paramHeavy += ('/// <param name="p' + $i + '">值。</param>') }
    $paramHeavy += @('public void M() { }')
    $paramResult = Get-DocViolation -Lines $paramHeavy

    $ok = $true
    foreach ($rule in $expectedRules) {
        if ($actualRules -notcontains $rule) { Write-Host "SELFTEST FAIL: 期望 $rule 未命中"; $ok = $false }
    }
    if ($actualRules -contains 'C1' -or $actualRules -contains 'C5') { Write-Host 'SELFTEST FAIL: 8 行样例误报块长规则'; $ok = $false }
    if ($c3Lines -notcontains 4) { Write-Host 'SELFTEST FAIL: AM2-18 未被识别为追踪号'; $ok = $false }
    if ($c3Lines -contains 5) { Write-Host 'SELFTEST FAIL: UTF-8 / AES-256 被误判为追踪号'; $ok = $false }
    if ($longRules -ne @('C1')) { Write-Host "SELFTEST FAIL: 26 行块期望仅 C1，实际 $($longRules -join ',')"; $ok = $false }
    if ($shortResult.Count -ne 0) { Write-Host "SELFTEST FAIL: 干净样例误报 $($shortResult.Count) 条"; $ok = $false }
    if ($paramResult.Count -ne 0) { Write-Host "SELFTEST FAIL: 15 个 param 的块被误报为超长（$($paramResult.Count) 条）"; $ok = $false }

    if ($ok) { Write-Host 'SELFTEST PASS: 规则正/负样例均符合预期'; exit 0 }
    exit 1
}

if (-not $BaselinePath) { $BaselinePath = Join-Path $PSScriptRoot 'comment-budget-baseline.json' }

$roots = @()
if ($Path) {
    foreach ($p in $Path) {
        if (Test-Path -LiteralPath $p) { $roots += (Resolve-Path -LiteralPath $p).Path } else { Write-Host "跳过不存在的路径：$p" }
    }
} else {
    foreach ($d in $script:DefaultPaths) {
        $full = Join-Path $script:RepoRoot $d
        if (Test-Path -LiteralPath $full) { $roots += $full }
    }
}
if ($roots.Count -eq 0) { Write-Host '未找到可扫描目录'; exit 1 }

$files = @()
foreach ($root in $roots) {
    $files += Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs -File |
        Where-Object {
            $_.FullName -notmatch '\\(bin|obj)\\' -and
            $_.Name -notlike '*.g.cs'
        }
}

$violations = @()
foreach ($f in $files) {
    $lines = @(Get-Content -LiteralPath $f.FullName -Encoding UTF8)
    $items = Get-DocViolation -Lines $lines
    foreach ($it in $items) {
        $rel = $f.FullName.Substring($script:RepoRoot.Length).TrimStart('\', '/')
        $violations += [pscustomobject]@{
            File = $rel; Rule = $it.Rule; Line = $it.Line; Length = $it.Length; Text = $it.Text
        }
    }
}

# 基线：{ "files": { "<相对路径>": { "C1": 3, ... } } }
$baseline = @{}
if ((Test-Path -LiteralPath $BaselinePath) -and -not $UpdateBaseline -and -not $NoBaseline) {
    $json = Get-Content -LiteralPath $BaselinePath -Raw | ConvertFrom-Json
    if ($json.files) {
        foreach ($prop in $json.files.PSObject.Properties) {
            $inner = @{}
            foreach ($rp in $prop.Value.PSObject.Properties) { $inner[$rp.Name] = [int]$rp.Value }
            $baseline[$prop.Name] = $inner
        }
    }
}

if ($Report) {
    Write-Host '=== 全量违规清单（file:line rule 内容）==='
    foreach ($v in ($violations | Sort-Object File, Line)) {
        if ($v.Length -gt 0) { Write-Host ("{0}:{1} {2} 块 {3} 行" -f $v.File, $v.Line, $v.Rule, $v.Length) }
        else { Write-Host ("{0}:{1} {2} {3}" -f $v.File, $v.Line, $v.Rule, $v.Text) }
    }
    Write-Host ''
}

$current = @{}
foreach ($v in $violations) {
    if (-not $current.ContainsKey($v.File)) { $current[$v.File] = @{} }
    if (-not $current[$v.File].ContainsKey($v.Rule)) { $current[$v.File][$v.Rule] = 0 }
    $current[$v.File][$v.Rule]++
}

if ($UpdateBaseline) {
    $payload = [ordered]@{ generatedAt = (Get-Date -Format 'yyyy-MM-dd'); note = '存量豁免基线：仅对超出本基线的新增注释违规判定失败'; files = [ordered]@{} }
    foreach ($file in ($current.Keys | Sort-Object)) {
        $payload.files[$file] = [ordered]@{}
        foreach ($rule in ($current[$file].Keys | Sort-Object)) { $payload.files[$file][$rule] = $current[$file][$rule] }
    }
    $payload | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $BaselinePath -Encoding UTF8
    Write-Host "基线已更新：$BaselinePath（文件 $($current.Count) 个）"
    exit 0
}

$allowed = { param($file, $rule) if ($NoBaseline) { 0 } elseif ($baseline.ContainsKey($file) -and $baseline[$file].ContainsKey($rule)) { $baseline[$file][$rule] } else { 0 } }

$breaches = @()
$shrunk = @()
foreach ($file in $current.Keys) {
    foreach ($rule in $current[$file].Keys) {
        $have = $current[$file][$rule]
        $base = & $allowed $file $rule
        if ($have -gt $base) { $breaches += [pscustomobject]@{ File = $file; Rule = $rule; Have = $have; Base = $base } }
        elseif ($have -lt $base) { $shrunk += [pscustomobject]@{ File = $file; Rule = $rule; Have = $have; Base = $base } }
    }
}

# 明细输出（仅新增部分，避免存量噪音）
$errorBreach = @($breaches | Where-Object { $script:RuleSeverity[$_.Rule] -eq 'error' })
$warnBreach = @($breaches | Where-Object { $script:RuleSeverity[$_.Rule] -ne 'error' })

if ($breaches.Count -gt 0) {
    Write-Host ''
    Write-Host '=== 新增注释违规（超出基线）==='
    foreach ($b in $breaches) {
        Write-Host ("[{0}] {1}  {2} (当前 {3} / 基线 {4}) —— {5}" -f $script:RuleSeverity[$b.Rule].ToUpper(), $b.Rule, $b.File, $b.Have, $b.Base, $script:RuleText[$b.Rule])
        $detail = $violations | Where-Object { $_.File -eq $b.File -and $_.Rule -eq $b.Rule } | Select-Object -First 5
        foreach ($d in $detail) {
            $snippet = $d.Text
            if ($snippet.Length -gt 90) { $snippet = $snippet.Substring(0, 90) + '…' }
            if ($d.Length -gt 0) { Write-Host ("        L{0}  {1} 行文档块" -f $d.Line, $d.Length) }
            elseif ($snippet) { Write-Host ("        L{0}  {1}" -f $d.Line, $snippet) }
        }
    }
}

if ($shrunk.Count -gt 0) {
    Write-Host ''
    Write-Host '=== 存量已下降（可下调基线）==='
    foreach ($s in $shrunk) { Write-Host ("{0} {1}: {2} → {3}" -f $s.Rule, $s.File, $s.Base, $s.Have) }
}

$total = $violations.Count
Write-Host ''
Write-Host ("扫描文件 {0} 个；注释违规存量 {1} 条；超出基线 {2} 条（error {3} / warn {4}）" -f $files.Count, $total, $breaches.Count, $errorBreach.Count, $warnBreach.Count)

if ($errorBreach.Count -gt 0) { Write-Host '结论：FAIL —— 新增错误级注释违规，请按注释规范 §2.5 收敛'; exit 1 }
Write-Host '结论：PASS'
exit 0
