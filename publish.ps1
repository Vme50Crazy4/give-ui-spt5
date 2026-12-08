# 用 GitHub PAT 创建仓库并推送（在 repo 目录内运行）
# 用法：
#   $env:GITHUB_TOKEN = "ghp_xxx"      # 只需 repo 权限
#   powershell -ExecutionPolicy Bypass -File .\publish.ps1
param(
    [string]$Owner = "xSus",
    [string]$Repo  = "give-ui-spt5",
    [string]$Token = $env:GITHUB_TOKEN
)

if (-not $Token) { Write-Error "缺少 GITHUB_TOKEN 环境变量（需要一个带 repo 权限的 PAT）"; exit 1 }

$headers = @{ Authorization = "token $Token"; "User-Agent" = "give-ui-publish" }
$body = @{
    name        = $Repo
    description = "SPT 5.0.x port of give-ui (non-original, based on angel-git/give-ui) + item category tree"
    private     = $false
    has_issues  = $true
    has_wiki    = $false
} | ConvertTo-Json

try {
    Invoke-RestMethod -Uri "https://api.github.com/user/repos" -Method Post -Headers $headers -Body $body -ContentType "application/json" | Out-Null
    Write-Host "仓库已创建: https://github.com/$Owner/$Repo"
} catch {
    Write-Host "创建仓库返回: $($_.Exception.Message)（若已存在可忽略）"
}

git remote remove origin 2>$null
git remote add origin "https://x-access-token:$Token@github.com/$Owner/$Repo.git"
git push -u origin main
Write-Host "完成: https://github.com/$Owner/$Repo"
