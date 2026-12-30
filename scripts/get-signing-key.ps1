# Lê a chave do JWT no SSM do provedor escolhido e a coloca em $env:Jwt__SigningKey nesta sessão,
# para o k8s/scripts/create-secrets.ps1 da aplicação usar o mesmo valor. Nenhum valor é impresso.
# Uso: ./scripts/get-signing-key.ps1 -CloudProvider localstack|aws
param(
    [string]$CloudProvider = $(if ($env:CLOUD_PROVIDER) { $env:CLOUD_PROVIDER } else { 'localstack' }),
    [string]$AwsRegion = $(if ($env:AWS_REGION) { $env:AWS_REGION } else { 'us-east-1' }),
    [string]$ParameterName = $(if ($env:JWT_SIGNING_KEY_PARAMETER) { $env:JWT_SIGNING_KEY_PARAMETER } else { '/oficina/jwt/signing-key' }),
    [string]$LocalstackEndpoint = $(if ($env:LOCALSTACK_ENDPOINT) { $env:LOCALSTACK_ENDPOINT } else { 'http://localhost:4566' })
)
$ErrorActionPreference = 'Stop'

if ($CloudProvider -cnotin 'localstack', 'aws') { throw "CloudProvider deve ser `"localstack`" ou `"aws`" (recebido: `"$CloudProvider`")." }
if (-not (Get-Command aws -ErrorAction SilentlyContinue)) { throw 'AWS CLI v2 não encontrado no PATH.' }

$awsVariables = 'AWS_REGION', 'AWS_DEFAULT_REGION', 'AWS_PAGER', 'AWS_PROFILE', 'AWS_ACCESS_KEY_ID', 'AWS_SECRET_ACCESS_KEY', 'AWS_SESSION_TOKEN'
$previous = @{}
foreach ($name in $awsVariables) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
$value = $null
try {
    $env:AWS_REGION = $AwsRegion
    $env:AWS_DEFAULT_REGION = $AwsRegion
    $env:AWS_PAGER = ''
    if ($CloudProvider -eq 'localstack') {
        # Credenciais fictícias e endpoint do LocalStack: nunca consulta a AWS real.
        $env:AWS_PROFILE = $null
        $env:AWS_SESSION_TOKEN = $null
        $env:AWS_ACCESS_KEY_ID = 'test'
        $env:AWS_SECRET_ACCESS_KEY = 'test'
        $endpoint = @('--endpoint-url', $LocalstackEndpoint)
    }
    else {
        if ($env:AWS_ENDPOINT_URL) { throw 'AWS_ENDPOINT_URL está definida. Remova-a para usar a AWS.' }
        $endpoint = @()
    }

    $value = aws @endpoint ssm get-parameter --name $ParameterName --with-decryption --query Parameter.Value --output text
    if ($LASTEXITCODE -ne 0 -or -not $value) { throw "Não foi possível ler $ParameterName em $CloudProvider. Rode antes o ensure-signing-key." }
}
finally {
    # Remove-Item em vez de SetEnvironmentVariable: no PowerShell 7, $null vira "" e a variável ficaria vazia.
    foreach ($name in $awsVariables) {
        if ($null -eq $previous[$name]) { Remove-Item "env:$name" -ErrorAction SilentlyContinue }
        else { Set-Item "env:$name" $previous[$name] }
    }
}
# O ambiente é do processo: a variável continua definida depois que o script termina.
$env:Jwt__SigningKey = $value
$value = $null
Write-Output "Jwt__SigningKey definida nesta sessão a partir de $ParameterName ($CloudProvider)."
