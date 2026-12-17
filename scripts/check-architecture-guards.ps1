#Requires -Version 5.1
<#
.SYNOPSIS
架构护栏与工程化门禁（CR-05）。

.DESCRIPTION
基于正则/轻量文本扫描，对 Mud.HttpUtils 生产源码施加以下护栏（仅扫生产源码，
排除 bin/obj/Demos/Tests）：

  1) 静态可变字段（失败级）：禁止在 Abstractions/Client/Resilience/主包生产源码新增
     `private/internal/public static` 可变字段（含 `static readonly` 可变容器、
     `static ... { get; set; }`）。Compat 适配目录豁免。采用"按文件计数基线"做**增量**判定：
     当前计数 > 基线 ⇒ 失败（新增违规）；< 基线 ⇒ 提示可下调基线。（计数法不捕获同删同增，见备注。）
  2) 条件编译（失败级）：`#if NET*` 按文件计数与总量做增量判定；总量超出预算目标仅告警。
     方案目标：3.3 结束 ≤120、4.0 ≤30（仅 Compat）。此处对"新增"严格失败，对"存量总量"告警。
  3) 长参数公共 API（告警级）：public/protected 方法或构造函数参数 > 8 时输出 warning 清单（不失败）。
  4) 可变诊断对象注入（告警级）：`AddSingleton(<变量>)` 形式的潜在 ImplementationInstance 注入，
     列出供人工评审（CR-03 逐步消化）。

.PARAMETER UpdateBaseline
重新生成基线文件（把当前状态记为基线）。

.PARAMETER BaselinePath
基线文件路径（默认 scripts/architecture-guards-baseline.json）。

.PARAMETER SelfTest
运行内置正则自检（正/负样例断言），不扫描仓库。用于保证护栏规则本身正确。

.EXAMPLE
pwsh scripts/check-architecture-guards.ps1
pwsh scripts/check-architecture-guards.ps1 -UpdateBaseline
pwsh scripts/check-architecture-guards.ps1 -SelfTest
#>
param(
    [switch]$UpdateBaseline,
    [string]$BaselinePath,
    [switch]$SelfTest
)

$ErrorActionPreference = "Stop"

# ---- 规则正则（提取为可复用，便于自检）----
# 静态可变字段：`static [readonly] <type> <name> =|;|{ get`（方法签名 name 后为 `(`，自然排除）
$script:StaticFieldRegex = [regex]'(private|internal|public|protected)\s+static\s+(readonly\s+)?[A-Za-z_][\w<>\[\],.?\s]*?\s+([A-Za-z_]\w*)\s*(=|;|\{\s*get)'
$script:IfNetRegex = [regex]'#if\s+NET'
$script:SingletonInstanceRegex = [regex]'\bAddSingleton\s*\(\s*[A-Za-z_]\w*\s*\)'
$script:MethodSigRegex = [regex]'\b(public|protected)\s+(static\s+)?[A-Za-z_][\w<>\[\],.?]*\s+[A-Za-z_]\w*\s*\(([^)]*)\)'

function Test-StaticFieldLine {
    param([string]$Line)
    if ($Line -match '^\s*//' -or $Line -match '^\s*\*') { return $false }
    return ($script:StaticFieldRegex.IsMatch($Line))
}

# 统计方法/构造函数参数个数（忽略泛型尖括号内的逗号）
function Get-ParameterCount {
    param([string]$ParamList)
    if ([string]::IsNullOrWhiteSpace($ParamList)) { return 0 }
    $depth = 0
    $count = 1
    foreach ($ch in $ParamList.ToCharArray()) {
        if ($ch -eq '<') { $depth++ }
        elseif ($ch -eq '>') { if ($depth -gt 0) { $depth-- } }
        elseif ($ch -eq ',' -and $depth -eq 0) { $count++ }
    }
    return $count
}

# ---- 内置自检 ----
if ($SelfTest) {
    $fail = 0
    # 静态字段正例（应命中）
    $positives = @(
        'internal static Action<AllowedDomainsChangedEvent>? Sink { get; set; }',
        'private static int _ssrfGuidanceLogged;',
        'private static readonly ConcurrentDictionary<Type, byte> s_cache = new();',
        'private static HashSet<string> _runtimeDomains = new(StringComparer.OrdinalIgnoreCase);',
        'public static bool GeneratedOnlyMode { get; set; }'
    )
    # 静态字段负例（不应命中）
    $negatives = @(
        'internal static bool HasAnyUsableApp(IAppManager<IMudAppContext>? manager)',
        'private static string GetContentType(string fileName)',
        'public static string Serialize<T>(T obj)',
        'internal static void WarnIfStrictModeWithoutAllowlist(IServiceProvider sp)',
        '        // private static int CommentedOut;'
    )
    foreach ($p in $positives) { if (-not (Test-StaticFieldLine $p)) { Write-Host "SELFTEST FAIL(positive miss): $p"; $fail++ } }
    foreach ($n in $negatives) { if (Test-StaticFieldLine $n) { Write-Host "SELFTEST FAIL(negative hit): $n"; $fail++ } }

    # 参数计数：泛型内逗号不应多计
    if ((Get-ParameterCount 'string a, int b, Dictionary<string, int> c') -ne 3) { Write-Host 'SELFTEST FAIL: param count generic'; $fail++ }
    if ((Get-ParameterCount '') -ne 0) { Write-Host 'SELFTEST FAIL: param count empty'; $fail++ }
    if ((Get-ParameterCount 'int x') -ne 1) { Write-Host 'SELFTEST FAIL: param count one'; $fail++ }

    # ImplementationInstance 启发式
    if (-not ($script:SingletonInstanceRegex.IsMatch('services.AddSingleton(created);'))) { Write-Host 'SELFTEST FAIL: AddSingleton(instance)'; $fail++ }
    if ($script:SingletonInstanceRegex.IsMatch('services.AddSingleton<IFoo, Foo>();')) { Write-Host 'SELFTEST FAIL: generic registration false hit'; $fail++ }

    # #if NET
    if (-not ($script:IfNetRegex.IsMatch('#if NET6_0_OR_GREATER'))) { Write-Host 'SELFTEST FAIL: #if NET'; $fail++ }

    if ($fail -eq 0) { Write-Host 'SELFTEST PASS: 全部护栏规则断言通过。'; exit 0 }
    Write-Host "SELFTEST FAILED: $fail 项不通过。"
    exit 1
}

$repoRoot = (Resolve-Path "$PSScriptRoot/..").Path
if ([string]::IsNullOrWhiteSpace($BaselinePath)) {
    $BaselinePath = Join-Path $repoRoot "scripts/architecture-guards-baseline.json"
}

$sourceRoots = @("Mud.HttpUtils.Client", "Mud.HttpUtils.Abstractions", "Mud.HttpUtils.Resilience", "Mud.HttpUtils")
$excludeDir = '\\(bin|obj|Demos|Tests)\\'

$files = @()
foreach ($root in $sourceRoots) {
    $p = Join-Path $repoRoot $root
    if (Test-Path $p) {
        $files += Get-ChildItem -Path $p -Recurse -Filter *.cs -File |
            Where-Object { $_.FullName -notmatch $excludeDir }
    }
}

function Get-RelPath {
    param([string]$FullName)
    $rel = $FullName.Substring($repoRoot.Length).TrimStart('\', '/')
    return ($rel -replace '\\', '/')
}

$staticCounts = @{}
$ifCounts = @{}
$publicParamWarnings = @()
$singletonWarnings = @()

foreach ($f in $files) {
    $rel = Get-RelPath $f.FullName
    $isCompat = $rel -match '/Compat/|/(Helpers/)?Compat/'
    $lines = Get-Content -LiteralPath $f.FullName
    $staticCnt = 0
    $ifCnt = 0
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $lineNo = $i + 1
        if ($script:IfNetRegex.IsMatch($line)) { $ifCnt++ }
        if (-not $isCompat -and (Test-StaticFieldLine $line)) { $staticCnt++ }
        if ($line -match '^\s*\w.*\(' -or $line -match '\b(public|protected)\b') {
            $m = $script:MethodSigRegex.Match($line)
            if ($m.Success) {
                $pc = Get-ParameterCount $m.Groups[3].Value
                if ($pc -gt 8) {
                    $publicParamWarnings += ("{0}:{1}  ({2} 参)" -f $rel, $lineNo, $pc)
                }
            }
        }
        if ($script:SingletonInstanceRegex.IsMatch($line)) {
            $singletonWarnings += ("{0}:{1}" -f $rel, $lineNo)
        }
    }
    if ($staticCnt -gt 0) { $staticCounts[$rel] = $staticCnt }
    if ($ifCnt -gt 0) { $ifCounts[$rel] = $ifCnt }
}

$totalIf = 0
foreach ($v in $ifCounts.Values) { $totalIf += $v }

# ---- 更新基线模式 ----
if ($UpdateBaseline) {
    $obj = [ordered]@{
        generatedAt            = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
        staticFields           = $staticCounts
        conditionalCompilation  = $ifCounts
        totalConditionalCompilation = $totalIf
    }
    ($obj | ConvertTo-Json -Depth 6) | Set-Content -LiteralPath $BaselinePath -Encoding UTF8
    Write-Host "已生成架构护栏基线：$BaselinePath"
    Write-Host ("  静态可变字段文件数：{0}；#if NET* 文件数：{1}；#if NET* 总量：{2}" -f $staticCounts.Count, $ifCounts.Count, $totalIf)
    exit 0
}

# ---- 载入基线 ----
$baseline = $null
if (Test-Path $BaselinePath) {
    $baseline = Get-Content -LiteralPath $BaselinePath -Raw | ConvertFrom-Json
} else {
    Write-Host "::warning:: 未找到基线文件 $BaselinePath，请先运行 -UpdateBaseline。本次仅输出当前统计。"
}

$violations = @()
$improvements = @()

if ($baseline -ne $null) {
    $baselineStatic = @{}
    if ($baseline.staticFields) { $baseline.staticFields.PSObject.Properties | ForEach-Object { $baselineStatic[$_.Name] = [int]$_.Value } }
    $baselineIf = @{}
    if ($baseline.conditionalCompilation) { $baseline.conditionalCompilation.PSObject.Properties | ForEach-Object { $baselineIf[$_.Name] = [int]$_.Value } }

    foreach ($k in $staticCounts.Keys) {
        $cur = $staticCounts[$k]
        $base = if ($baselineStatic.ContainsKey($k)) { $baselineStatic[$k] } else { 0 }
        if ($cur -gt $base) { $violations += ("[静态可变字段] {0}：当前 {1}，基线 {2}（新增 {3}）" -f $k, $cur, $base, ($cur - $base)) }
        elseif ($cur -lt $base) { $improvements += ("[静态可变字段] {0}：当前 {1}，基线 {2}（可下调 {3}）" -f $k, $cur, $base, ($base - $cur)) }
    }
    foreach ($k in $ifCounts.Keys) {
        $cur = $ifCounts[$k]
        $base = if ($baselineIf.ContainsKey($k)) { $baselineIf[$k] } else { 0 }
        if ($cur -gt $base) { $violations += ("[条件编译] {0}：当前 {1}，基线 {2}（新增 {3}）" -f $k, $cur, $base, ($cur - $base)) }
        elseif ($cur -lt $base) { $improvements += ("[条件编译] {0}：当前 {1}，基线 {2}（可下调 {3}）" -f $k, $cur, $base, ($base - $cur)) }
    }
}

# ---- 输出 ----
Write-Host ("扫描生产源文件 {0} 个；#if NET* 总量 {1}（方案目标：3.3 ≤120、4.0 ≤30）。" -f $files.Count, $totalIf)

if ($publicParamWarnings.Count -gt 0) {
    Write-Host "::warning:: 公共 API 参数 > 8（防新增长参数 API，人工评审）："
    $publicParamWarnings | ForEach-Object { Write-Host "  - $_" }
}
if ($singletonWarnings.Count -gt 0) {
    Write-Host "::warning:: 潜在 ImplementationInstance 可变对象注入（AddSingleton(实例)，CR-03 逐步消化）："
    $singletonWarnings | ForEach-Object { Write-Host "  - $_" }
}
if ($improvements.Count -gt 0) {
    Write-Host "提示：以下项低于基线，可运行 -UpdateBaseline 下调基线："
    $improvements | ForEach-Object { Write-Host "  - $_" }
}

$exitCode = 0
if ($violations.Count -gt 0) {
    Write-Host "::error:: 架构护栏检测到新增违规（静态可变字段 / 条件编译）："
    $violations | ForEach-Object { Write-Host "  - $_" }
    $exitCode = 1
}
if ($exitCode -eq 0) { Write-Host "架构护栏校验通过。" }
exit $exitCode