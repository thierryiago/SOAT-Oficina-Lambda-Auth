#!/usr/bin/env sh
# Cria a chave de assinatura do JWT no SSM do provedor escolhido, se ela ainda não existir.
# A Lambda emite o token com essa chave e a API valida com a mesma (Jwt__SigningKey).
# Uso: CLOUD_PROVIDER=localstack|aws sh scripts/ensure-signing-key.sh
# Para adotar uma chave que a API já usa, defina JWT_SIGNING_KEY antes de rodar.
# Se o parâmetro já existe com outro valor, o script falha; JWT_SIGNING_KEY_OVERWRITE=true substitui.
# Nenhum valor é impresso.
set -eu

CLOUD_PROVIDER="${CLOUD_PROVIDER:-localstack}"
AWS_REGION="${AWS_REGION:-us-east-1}"
PARAMETER_NAME="${JWT_SIGNING_KEY_PARAMETER:-/oficina/jwt/signing-key}"
LOCALSTACK_ENDPOINT="${LOCALSTACK_ENDPOINT:-http://localhost:4566}"
OVERWRITE="${JWT_SIGNING_KEY_OVERWRITE:-false}"
MINIMUM_BYTES=32

fail() { echo "ERRO: $*" >&2; exit 1; }

case "$CLOUD_PROVIDER" in
  localstack | aws) ;;
  *) fail "CLOUD_PROVIDER deve ser \"localstack\" ou \"aws\" (recebido: \"$CLOUD_PROVIDER\")." ;;
esac
command -v aws >/dev/null 2>&1 || fail "AWS CLI v2 não encontrado no PATH."

export AWS_REGION AWS_DEFAULT_REGION="$AWS_REGION" AWS_PAGER=""
if [ "$CLOUD_PROVIDER" = localstack ]; then
  # Credenciais fictícias: nunca usa as da AWS real contra o LocalStack.
  unset AWS_PROFILE AWS_SESSION_TOKEN
  export AWS_ACCESS_KEY_ID=test AWS_SECRET_ACCESS_KEY=test
  aws_cli() { aws --endpoint-url "$LOCALSTACK_ENDPOINT" "$@"; }
  identity_hint="O LocalStack não respondeu em $LOCALSTACK_ENDPOINT."
else
  [ -z "${AWS_ENDPOINT_URL:-}" ] || fail "AWS_ENDPOINT_URL está definida. Remova-a para usar a AWS."
  aws_cli() { aws "$@"; }
  identity_hint="Credenciais da AWS ausentes ou expiradas. Inicie o Learner Lab e exporte as novas."
fi

account="$(aws_cli sts get-caller-identity --query Account --output text)" || fail "$identity_hint"
echo "Destino: $CLOUD_PROVIDER, conta $account, região $AWS_REGION, parâmetro $PARAMETER_NAME"

byte_count() { printf '%s' "$1" | wc -c | tr -d ' '; }

version="$(aws_cli ssm describe-parameters --parameter-filters "Key=Name,Values=$PARAMETER_NAME" \
  --query 'Parameters[0].Version' --output text)" || fail "Não foi possível consultar o SSM."
overwrite_flag=""
if [ "$version" != "None" ] && [ -n "$version" ]; then
  current="$(aws_cli ssm get-parameter --name "$PARAMETER_NAME" --with-decryption \
    --query Parameter.Value --output text)" || fail "Não foi possível ler $PARAMETER_NAME."
  if [ -z "${JWT_SIGNING_KEY:-}" ]; then
    # Sem chave informada: não troca, para não invalidar os tokens nem desalinhar a API. Só confere o tamanho.
    [ "$(byte_count "$current")" -ge "$MINIMUM_BYTES" ] \
      || fail "$PARAMETER_NAME existe, mas tem menos de $MINIMUM_BYTES bytes. Troque o valor com cuidado: a API precisa da mesma chave."
    unset current
    echo "A chave já existe (versão $version). JWT_SIGNING_KEY não foi informada, então nada foi alterado."
    exit 0
  fi
  if [ "$current" = "$JWT_SIGNING_KEY" ]; then
    unset current
    echo "A chave do SSM já é a informada (versão $version); nada alterado."
    exit 0
  fi
  unset current
  [ "$OVERWRITE" = true ] || fail "JWT_SIGNING_KEY é diferente da chave em $PARAMETER_NAME (versão $version), que não foi alterada. \
Com chaves diferentes, a API responde 401 aos tokens da Lambda. Para substituir o valor do SSM, rode de novo com \
JWT_SIGNING_KEY_OVERWRITE=true. Isso invalida todos os tokens já emitidos, e a Lambda só lê a nova chave em um novo \
ambiente de execução (cold start ou novo deploy)."
  overwrite_flag="--overwrite"
fi

if [ -n "${JWT_SIGNING_KEY:-}" ]; then
  key="$JWT_SIGNING_KEY"
  origin="valor de JWT_SIGNING_KEY"
else
  command -v openssl >/dev/null 2>&1 || fail "openssl não encontrado para gerar a chave. Defina JWT_SIGNING_KEY."
  key="$(openssl rand -base64 48 | tr -d '\n')"
  origin="gerada com 48 bytes aleatórios"
fi
[ "$(byte_count "$key")" -ge "$MINIMUM_BYTES" ] || fail "A chave precisa ter pelo menos $MINIMUM_BYTES bytes em UTF-8."

# Pelo arquivo, e não pela linha de comando, para a chave não aparecer na lista de processos.
value_file="$(mktemp)"
trap 'rm -f "$value_file"' EXIT
chmod 600 "$value_file"
printf '%s' "$key" > "$value_file"
new_version="$(aws_cli ssm put-parameter --name "$PARAMETER_NAME" --type SecureString $overwrite_flag \
  --description "Chave HS256 do JWT do cliente, compartilhada entre a Lambda de autenticação e a API" \
  --value "file://$value_file" --query Version --output text)" \
  || fail "Não foi possível gravar $PARAMETER_NAME."
unset key
if [ -n "$overwrite_flag" ]; then
  echo "Chave substituída ($origin), versão $new_version. Atualize o Jwt__SigningKey da API e publique uma nova versão da Lambda."
else
  echo "Chave criada ($origin), versão $new_version."
fi
