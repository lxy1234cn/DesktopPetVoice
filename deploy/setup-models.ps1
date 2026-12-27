[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $env:USERPROFILE '.dsh\speech-to-text\sensevoice\models')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# Windows PowerShell 5.1 默认可能没有启用 TLS 1.2。
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
} catch {
}

$origins = @(
    'https://huggingface.co',
    'https://hf-mirror.com'
)

$files = @(
    [pscustomobject]@{
        RelativePath = 'sensevoice-onnx\model.int8.onnx'
        RemotePath   = '/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/2365baeacb507f821a0c8120fcee3d484dba7a07/model.int8.onnx'
        Size         = 239233841
        Sha256       = 'c71f0ce00bec95b07744e116345e33d8cbbe08cef896382cf907bf4b51a2cd51'
    },
    [pscustomobject]@{
        RelativePath = 'sensevoice-onnx\tokens.txt'
        RemotePath   = '/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/2365baeacb507f821a0c8120fcee3d484dba7a07/tokens.txt'
        Size         = 315894
        Sha256       = 'f449eb28dc567533d7fa59be34e2abca8784f771850c78a47fb731a31429a1dc'
    },
    [pscustomobject]@{
        RelativePath = 'silero\silero_vad.onnx'
        RemotePath   = '/csukuangfj/vad/resolve/fba88cd2e921609e7675c3aaf51e0b9b295da4bc/silero_vad.onnx'
        Size         = 1807522
        Sha256       = 'a35ebf52fd3ce5f1469b2a36158dba761bc47b973ea3382b3186ca15b1f5af28'
    }
)

function Test-ModelFile {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][long]$Size,
        [Parameter(Mandatory = $true)][string]$Sha256
    )

    if (-not (Test-Path -LiteralPath $Path)) {
        return $false
    }

    $item = Get-Item -LiteralPath $Path
    if ($item.Length -ne $Size) {
        return $false
    }

    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    return $hash -eq $Sha256
}

Write-Host "模型目标目录: $Destination"

foreach ($file in $files) {
    $target = Join-Path $Destination $file.RelativePath
    $parent = Split-Path -Parent $target
    if (-not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }

    if (Test-ModelFile -Path $target -Size $file.Size -Sha256 $file.Sha256) {
        Write-Host "[已存在且校验通过] $($file.RelativePath)"
        continue
    }

    if (Test-Path -LiteralPath $target) {
        Write-Host "[已有文件校验不通过，重新下载] $($file.RelativePath)"
        Remove-Item -LiteralPath $target -Force
    }

    $temp = "$target.part"
    $downloaded = $false

    foreach ($origin in $origins) {
        $url = $origin.TrimEnd('/') + $file.RemotePath
        try {
            if (Test-Path -LiteralPath $temp) {
                Remove-Item -LiteralPath $temp -Force
            }

            Write-Host "[下载] $($file.RelativePath) <- $url"
            Invoke-WebRequest -Uri $url -OutFile $temp -UseBasicParsing -TimeoutSec 7200

            if (-not (Test-ModelFile -Path $temp -Size $file.Size -Sha256 $file.Sha256)) {
                $actualSize = if (Test-Path -LiteralPath $temp) { (Get-Item -LiteralPath $temp).Length } else { 0 }
                throw "下载文件校验失败（大小 $actualSize，期望 $($file.Size)）"
            }

            Move-Item -LiteralPath $temp -Destination $target -Force
            Write-Host "[完成] $($file.RelativePath)"
            $downloaded = $true
            break
        } catch {
            Write-Warning "本次下载失败: $($_.Exception.Message)"
            if (Test-Path -LiteralPath $temp) {
                Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue
            }
        }
    }

    if (-not $downloaded) {
        if (Test-Path -LiteralPath $temp) {
            Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue
        }
        Write-Error "所有下载源都失败: $($file.RelativePath)"
        exit 1
    }
}

Write-Host "模型已准备完成: $Destination"
