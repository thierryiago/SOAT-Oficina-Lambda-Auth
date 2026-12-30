# Constrói a imagem da function e publica no ECR do provedor escolhido.
# Uso: ./scripts/publish-image.ps1 -CloudProvider localstack|aws
# Sem parâmetros, usa as mesmas variáveis de ambiente do publish-image.sh.
param(
    [string]$CloudProvider = $(if ($env:CLOUD_PROVIDER) { $env:CLOUD_PROVIDER } else { 'localstack' }),
    [string]$AwsRegion = $(if ($env:AWS_REGION) { $env:AWS_REGION } else { 'us-east-1' }),
    [string]$EcrRepository = $(if ($env:ECR_REPOSITORY) { $env:ECR_REPOSITORY } else { 'oficina-auth' }),
    [string]$ImageTag = $env:IMAGE_TAG,
    [string]$LocalstackEndpoint = $(if ($env:LOCALSTACK_ENDPOINT) { $env:LOCALSTACK_ENDPOINT } else { 'http://localhost:4566' })
)
$ErrorActionPreference = 'Stop'

if ($CloudProvider -cnotin 'localstack', 'aws') { throw "CloudProvider deve ser `"localstack`" ou `"aws`" (recebido: `"$CloudProvider`")." }
if (-not (Get-Command aws -ErrorAction SilentlyContinue)) { throw 'AWS CLI v2 não encontrado no PATH.' }
if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker não encontrado no PATH.' }

$awsVariables = 'AWS_REGION', 'AWS_DEFAULT_REGION', 'AWS_PAGER', 'AWS_PROFILE', 'AWS_ACCESS_KEY_ID', 'AWS_SECRET_ACCESS_KEY', 'AWS_SESSION_TOKEN'
$previous = @{}
foreach ($name in $awsVariables) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
$metadata = [IO.Path]::GetTempFileName()
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $null = docker info --format '{{.ServerVersion}}'
    if ($LASTEXITCODE -ne 0) { throw 'O Docker não está respondendo. Abra o Docker Desktop.' }

    $revision = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { $revision = 'unknown' }
    # Código não commitado não pode se passar pelo commit.
    $suffix = if (git status --porcelain) { '-dirty' } else { '' }
    $revision = "$revision$suffix"
    if (-not $ImageTag) {
        $short = git rev-parse --short HEAD
        if ($LASTEXITCODE -ne 0) { throw 'Informe -ImageTag: não foi possível ler o commit do Git.' }
        $ImageTag = "$short$suffix"
    }

    $env:AWS_REGION = $AwsRegion
    $env:AWS_DEFAULT_REGION = $AwsRegion
    $env:AWS_PAGER = ''
    if ($CloudProvider -eq 'localstack') {
        # Credenciais fictícias: nunca usa as da AWS real contra o LocalStack.
        $env:AWS_PROFILE = $null
        $env:AWS_SESSION_TOKEN = $null
        $env:AWS_ACCESS_KEY_ID = 'test'
        $env:AWS_SECRET_ACCESS_KEY = 'test'
        $endpoint = @('--endpoint-url', $LocalstackEndpoint)
        $identityHint = "O LocalStack não respondeu em $LocalstackEndpoint."
        $ecrHint = 'No LocalStack, o ECR exige LOCALSTACK_AUTH_TOKEN de um plano que inclua o serviço.'
    }
    else {
        if ($env:AWS_ENDPOINT_URL) { throw 'AWS_ENDPOINT_URL está definida. Remova-a para publicar na AWS.' }
        $endpoint = @()
        $identityHint = 'Credenciais da AWS ausentes ou expiradas. Inicie o Learner Lab e exporte as novas.'
        $ecrHint = 'Confira se o Learner Lab permite usar o ECR.'
    }

    $account = aws @endpoint sts get-caller-identity --query Account --output text
    if ($LASTEXITCODE -ne 0) { throw $identityHint }
    Write-Output "Destino: $CloudProvider, conta $account, região $AwsRegion"

    # Provisório: o repositório passa a ser criado pelo Terraform da Lambda (LAMBDA-4/LAMBDA-9).
    $repositoryUri = aws @endpoint ecr describe-repositories --query "repositories[?repositoryName=='$EcrRepository'].repositoryUri" --output text
    if ($LASTEXITCODE -ne 0) { throw "Não foi possível consultar o ECR. $ecrHint" }
    if (-not $repositoryUri) {
        $repositoryUri = aws @endpoint ecr create-repository --repository-name $EcrRepository --image-scanning-configuration scanOnPush=true --image-tag-mutability MUTABLE --query repository.repositoryUri --output text
        if ($LASTEXITCODE -ne 0) { throw "Não foi possível criar o repositório $EcrRepository. $ecrHint" }
    }
    $registry = $repositoryUri.Split('/')[0]

    $password = aws @endpoint ecr get-login-password
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível obter a senha do ECR.' }
    $password | docker login --username AWS --password-stdin $registry
    if ($LASTEXITCODE -ne 0) { throw "Falha no login em $registry." }

    # O Lambda só aceita manifesto de imagem única. Sem provenance=false e sbom=false, o buildx publica um índice.
    docker buildx build --platform linux/amd64 --provenance=false --sbom=false --target runtime `
        --build-arg "VERSION=$ImageTag" --build-arg "VCS_REF=$revision" `
        --metadata-file $metadata -t "${repositoryUri}:$ImageTag" --push .
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao construir ou publicar a imagem.' }

    $digest = (Get-Content $metadata -Raw | ConvertFrom-Json).'containerimage.digest'
    if (-not $digest) { throw 'Imagem publicada, mas o digest não foi encontrado.' }
    Write-Output "Tag: ${repositoryUri}:$ImageTag"
    Write-Output "Image URI: $repositoryUri@$digest"
}
finally {
    # Remove-Item em vez de SetEnvironmentVariable: no PowerShell 7, $null vira "" e a variável ficaria vazia.
    foreach ($name in $awsVariables) {
        if ($null -eq $previous[$name]) { Remove-Item "env:$name" -ErrorAction SilentlyContinue }
        else { Set-Item "env:$name" $previous[$name] }
    }
    Remove-Item $metadata -ErrorAction SilentlyContinue
    Pop-Location
}
