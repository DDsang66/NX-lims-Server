<#
.SYNOPSIS
  创建 ODM-NX Cycle 0 演示配置并执行一次 Pilling 求值 + 确定性回放。

.DESCRIPTION
  1. POST /api/odm-nx/demo/seed（可重复执行，已存在项跳过）
  2. 读取返回的 suggestedExchangeRequestJson，POST /api/odm-nx/evaluation/run
  3. 打印运行结果（runId / outcome / validation / PillingCycle）
  4. POST /api/odm-nx/runs/{runId}/replay 验证确定性回放
  5. 可选：GET /api/odm-nx/config/references?resourceType=Parameter&key=PillingCycle

.EXAMPLE
  ./Scripts/odm-nx-demo-seed.ps1
  ./Scripts/odm-nx-demo-seed.ps1 -BaseUrl "http://localhost:5051" -SkipReplay
#>
param(
    [string]$BaseUrl = "http://localhost:5051",
    [switch]$SkipReplay,
    [switch]$ShowReferences
)

$ErrorActionPreference = "Stop"
$base = $BaseUrl.TrimEnd('/') + "/api/odm-nx"

function Post-Json([string]$Url, [string]$Body) {
    return Invoke-RestMethod -Method Post -Uri $Url -ContentType "application/json" -Body $Body
}

function Get-Json([string]$Url) {
    return Invoke-RestMethod -Method Get -Uri $Url
}

Write-Host "== 1. Demo Seed ==" -ForegroundColor Cyan
$seed = Post-Json "$base/demo/seed" "{}"
if (-not $seed.isSuccess) {
    throw "Seed failed [$($seed.errorCode)]: $($seed.error)"
}

$report = $seed.value
Write-Host "Seed success: $($report.success), ruleSet: $($report.pillingRuleSetReference)"
foreach ($step in $report.steps) {
    $suffix = if ($step.message) { " - $($step.message)" } else { "" }
    Write-Host ("  [{0}] {1}{2}" -f $step.status, $step.step, $suffix)
}
if (-not $report.success) {
    throw "Demo seed reported errors. See steps above."
}
if (-not $report.suggestedExchangeRequestJson) {
    throw "Seed did not return suggestedExchangeRequestJson."
}

Write-Host "`n== 2. Evaluation Run ==" -ForegroundColor Cyan
$requestJson = [string]$report.suggestedExchangeRequestJson
$run = Post-Json "$base/evaluation/run" $requestJson
if (-not $run.success) {
    throw "Evaluation failed [$($run.error.code)]: $($run.error.message)"
}

$data = $run.data
$pillingCycle = $data.parameters.PillingCycle
$requiresReview = $data.validation.requiresManualReview
Write-Host "RunId:          $($data.runId)"
Write-Host "Outcome:        $($data.outcome)"
Write-Host "Validation:     $($data.validation.status) (requiresManualReview=$requiresReview)"
Write-Host "PillingCycle:   $pillingCycle"
Write-Host "Parameters:     $($data.parameters | ConvertTo-Json -Depth 8 -Compress)"

if ($pillingCycle -ne 2000) {
    Write-Warning "Expected PillingCycle = 2000 for the suggested Woven demo request, got '$pillingCycle'."
}

if (-not $SkipReplay) {
    Write-Host "`n== 3. Deterministic Replay ==" -ForegroundColor Cyan
    $replay = Post-Json "$base/runs/$($data.runId)/replay" "{}"
    if (-not $replay.isSuccess) {
        throw "Replay failed [$($replay.errorCode)]: $($replay.error)"
    }
    $rv = $replay.value
    Write-Host "Replay IsMatch: $($rv.isMatch), differences: $($rv.differences.Count)"
    if (-not $rv.isMatch) {
        $rv.differences | ConvertTo-Json -Depth 8 | Write-Host
        Write-Warning "Replay reported differences."
    }
}

if ($ShowReferences) {
    Write-Host "`n== 4. Parameter References ==" -ForegroundColor Cyan
    $refs = Get-Json "$base/config/references?resourceType=Parameter&key=PillingCycle"
    if (-not $refs.isSuccess) {
        throw "Reference lookup failed [$($refs.errorCode)]: $($refs.error)"
    }
    Write-Host "Reference count: $($refs.value.usages.Count)"
    $refs.value.usages | ConvertTo-Json -Depth 8 | Write-Host
}

Write-Host "`nODM-NX demo seed & smoke run completed." -ForegroundColor Green
