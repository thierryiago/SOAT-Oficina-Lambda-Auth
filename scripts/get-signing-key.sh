#!/usr/bin/env sh
# Lê a chave do JWT no SSM do provedor escolhido, para a API usar o mesmo valor em Jwt__SigningKey.
# Uso (define a variável no shell atual, sem exibir o valor):
#   eval "$(CLOUD_PROVIDER=localstack|aws sh scripts/get-signing-key.sh --export)"
# Sem --export, nada é impresso além do erro de uso.
set -eu

CLOUD_PROVIDER="${CLOUD_PROVIDER:-localstack}"
AWS_REGION="${AWS_REGION:-us-east-1}"
PARAMETER_NAME="${JWT_SIGNING_KEY_PARAMETER:-/oficina/jwt/signing-key}"
LOCALSTACK_ENDPOINT="${LOCALSTACK_ENDPOINT:-http://localhost:4566}"

fail() { echo "ERRO: $*" >&2; exit 1; }

[ "${1:-}" = "--export" ] || fail "Use: eval \"\$(sh scripts/get-signing-key.sh --export)\". O valor só é escrito com --export, para o eval."
case "$CLOUD_PROVIDER" in
  localstack | aws) ;;
  *) fail "CLOUD_PROVIDER deve ser \"localstack\" ou \"aws\" (recebido: \"$CLOUD_PROVIDER\")." ;;
esac
command -v aws >/dev/null 2>&1 || fail "AWS CLI v2 não encontrado no PATH."
if [ "$CLOUD_PROVIDER" = aws ] && [ -n "${AWS_ENDPOINT_URL:-}" ]; then
  fail "AWS_ENDPOINT_URL está definida. Remova-a para usar a AWS."
fi

# Em subshell: as credenciais de teste do LocalStack não vazam para o shell que faz o eval.
value="$(
  export AWS_REGION AWS_DEFAULT_REGION="$AWS_REGION" AWS_PAGER=""
  if [ "$CLOUD_PROVIDER" = localstack ]; then
    # Credenciais fictícias e endpoint do LocalStack: nunca consulta a AWS real.
    unset AWS_PROFILE AWS_SESSION_TOKEN
    export AWS_ACCESS_KEY_ID=test AWS_SECRET_ACCESS_KEY=test
    aws --endpoint-url "$LOCALSTACK_ENDPOINT" ssm get-parameter --name "$PARAMETER_NAME" --with-decryption --query Parameter.Value --output text
  else
    aws ssm get-parameter --name "$PARAMETER_NAME" --with-decryption --query Parameter.Value --output text
  fi
)" || fail "Não foi possível ler $PARAMETER_NAME em $CLOUD_PROVIDER. Rode antes o ensure-signing-key."

# Aspas simples escapadas, para o eval não interpretar o valor.
escaped="$(printf '%s' "$value" | sed "s/'/'\\\\''/g")"
printf "export Jwt__SigningKey='%s'\n" "$escaped"
echo "Jwt__SigningKey lida de $PARAMETER_NAME ($CLOUD_PROVIDER)." >&2
