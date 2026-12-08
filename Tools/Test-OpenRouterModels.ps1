<#
.SYNOPSIS
    Sends the same NPC prompt in Kurdish Sorani (ckb), Arabic (ar) and English (en) to every free
    OpenRouter model and writes the replies to a report, so you can compare language quality.

.DESCRIPTION
    The API key is read from the OPENROUTER_API_KEY environment variable of this PowerShell window,
    or asked for (hidden input). It is never written to disk. The report goes to
    Logs\openrouter-model-test.md (Logs\ is git-ignored).

    After reading the report, put your preferred order in the Unity Dashboard secret
    OPENROUTER_MODELS (comma-separated ids), or edit ModelRouter.DefaultPriority.

.EXAMPLE
    .\Tools\Test-OpenRouterModels.ps1
.EXAMPLE
    .\Tools\Test-OpenRouterModels.ps1 -Models "google/gemma-4-31b-it:free","nvidia/nemotron-3.5-lightning:free"
#>
param(
    [string[]] $Models,
    [int] $MaxModels = 12,
    [int] $TimeoutSeconds = 40
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$reportDir = Join-Path $root 'Logs'
$report = Join-Path $reportDir 'openrouter-model-test.md'
New-Item -ItemType Directory -Force $reportDir | Out-Null

$key = $env:OPENROUTER_API_KEY
if ([string]::IsNullOrWhiteSpace($key)) {
    $secure = Read-Host 'OpenRouter API key (hidden, not saved)' -AsSecureString
    $key = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
}
if ([string]::IsNullOrWhiteSpace($key)) { throw 'No API key given.' }

function Get-Utf8Json([string] $uri, [hashtable] $headers, [string] $body) {
    # Windows PowerShell 5.1 guesses the wrong text encoding, so read and send raw UTF-8 bytes.
    $params = @{ Uri = $uri; UseBasicParsing = $true; Headers = $headers; TimeoutSec = $TimeoutSeconds }
    if ($body) {
        $params.Method = 'Post'
        $params.ContentType = 'application/json; charset=utf-8'
        $params.Body = [Text.Encoding]::UTF8.GetBytes($body)
    }
    $response = Invoke-WebRequest @params
    return ([Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray()) | ConvertFrom-Json)
}

if (-not $Models) {
    $all = Get-Utf8Json 'https://openrouter.ai/api/v1/models' @{} $null
    $Models = $all.data |
        Where-Object { $_.pricing.prompt -eq '0' -and $_.pricing.completion -eq '0' } |
        Where-Object { $_.id -notlike 'openrouter/*' -and $_.id -notlike '~*' } |
        Where-Object { $_.id -notmatch 'lyria|toolcall|1\.7b|embed|guard' } |
        Select-Object -ExpandProperty id -First $MaxModels
}
Write-Host "Testing $($Models.Count) free models..." -ForegroundColor Cyan

$system = @'
You are Hama, a 52-year-old sarcastic customer in KurdiMart, a small supermarket in the Kurdistan Region of Iraq, in a comedy video game. Mild roast mode: witty sarcasm. No slurs, nothing about religion, ethnicity, nationality, gender or disability, no sexual content, no real people.
Keep "reply" to one or two short sentences. Answer with ONLY this JSON:
{"reply":"...","emotion":"neutral|happy|angry|laughing|confused","action":"none|pay|haggle|complain|leave_store|tip|call_security","reputation_delta":0,"language":"en|ar|ckb"}
'@

$tests = [ordered]@{
    ckb = 'Reply in Central Kurdish (Sorani, Arabic script). Situation: a 1-liter bottle of cola costs 3,000 IQD here, the market price is 1,000 IQD. The shopkeeper says: "ئەمە نرخێکی باشە، بیکڕە!"'
    ar  = 'Reply in Arabic. Situation: a 1-liter bottle of cola costs 3,000 IQD here, the market price is 1,000 IQD. The shopkeeper says: "هذا سعر ممتاز، اشترِ!"'
    en  = 'Reply in English. Situation: a 1-liter bottle of cola costs 3,000 IQD here, the market price is 1,000 IQD. The shopkeeper says: "Great price, buy it!"'
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("# OpenRouter free-model test ($(Get-Date -Format 'yyyy-MM-dd HH:mm'))")
$lines.Add('')
$lines.Add('Same NPC prompt in Sorani (ckb), Arabic (ar) and English (en). Check: right language and script, natural wording, valid JSON, funny.')
$lines.Add('')

foreach ($model in $Models) {
    Write-Host "== $model" -ForegroundColor Yellow
    $lines.Add("## $model")
    $lines.Add('')
    $lines.Add('| lang | seconds | valid JSON | reply |')
    $lines.Add('|---|---|---|---|')
    foreach ($lang in $tests.Keys) {
        $merge = $model -like '*gemma*'
        $messages = if ($merge) { @(@{ role = 'user'; content = "$system`n`n$($tests[$lang])" }) }
                    else { @(@{ role = 'system'; content = $system }, @{ role = 'user'; content = $tests[$lang] }) }
        $body = @{ model = $model; messages = $messages; max_tokens = 220; temperature = 0.9 } | ConvertTo-Json -Depth 5
        $headers = @{ Authorization = "Bearer $key"; 'HTTP-Referer' = 'https://kurdimart.game'; 'X-Title' = 'KurdiMart model test' }
        $watch = [Diagnostics.Stopwatch]::StartNew()
        try {
            $result = Get-Utf8Json 'https://openrouter.ai/api/v1/chat/completions' $headers $body
            $text = [string]$result.choices[0].message.content
            if ($result.error) { $text = "ERROR: $($result.error.message)" }
        } catch {
            $text = "ERROR: $($_.Exception.Message)"
        }
        $watch.Stop()
        $clean = ($text -replace '(?s)<think>.*?</think>', '').Trim()
        $valid = 'no'
        $reply = $clean
        $start = $clean.IndexOf('{'); $end = $clean.LastIndexOf('}')
        if ($start -ge 0 -and $end -gt $start) {
            try {
                $json = $clean.Substring($start, $end - $start + 1) | ConvertFrom-Json
                if ($json.reply) { $valid = 'yes'; $reply = "$($json.reply)  _(emotion: $($json.emotion), action: $($json.action), rep: $($json.reputation_delta))_" }
            } catch { }
        }
        $reply = ($reply -replace '\|', '/' -replace '\r?\n', ' ')
        if ($reply.Length -gt 400) { $reply = $reply.Substring(0, 400) + '...' }
        $seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
        Write-Host "  [$lang] ${seconds}s json=$valid"
        $lines.Add("| $lang | $seconds | $valid | $reply |")
        Start-Sleep -Milliseconds 1500   # be gentle with the free-tier rate limit
    }
    $lines.Add('')
}

[IO.File]::WriteAllLines($report, $lines, (New-Object Text.UTF8Encoding $true))
Write-Host "Report: $report" -ForegroundColor Green
