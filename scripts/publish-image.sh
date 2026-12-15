#!/usr/bin/env sh
# Constrói a imagem da function e publica no ECR do provedor escolhido.
# Uso: CLOUD_PROVIDER=localstack|aws sh scripts/publish-image.sh
set -eu
cd "$(dirname "$0")/.."

CLOUD_PROVIDER="${CLOUD_PROVIDER:-localstack}"
AWS_REGION="${AWS_REGION:-us-east-1}"
ECR_REPOSITORY="${ECR_REPOSITORY:-oficina-auth}"
IMAGE_TAG="${IMAGE_TAG:-}"
LOCALSTACK_ENDPOINT="${LOCALSTACK_ENDPOINT:-http://localhost:4566}"

fail() { echo "ERRO: $*" >&2; exit 1; }

case "$CLOUD_PROVIDER" in
  localstack | aws) ;;
  *) fail "CLOUD_PROVIDER deve ser \"localstack\" ou \"aws\" (recebido: \"$CLOUD_PROVIDER\")." ;;
esac
command -v aws >/dev/null 2>&1 || fail "AWS CLI v2 não encontrado no PATH."
command -v docker >/dev/null 2>&1 || fail "Docker não encontrado no PATH."
docker info >/dev/null 2>&1 || fail "O Docker não está respondendo. Abra o Docker Desktop."

revision="$(git rev-parse HEAD 2>/dev/null || echo unknown)"
# Código não commitado não pode se passar pelo commit.
suffix=""
[ -z "$(git status --porcelain 2>/dev/null)" ] || suffix="-dirty"
revision="$revision$suffix"
if [ -z "$IMAGE_TAG" ]; then
  short="$(git rev-parse --short HEAD)" || fail "Informe IMAGE_TAG: não foi possível ler o commit do Git."
  IMAGE_TAG="$short$suffix"
fi

export AWS_REGION AWS_DEFAULT_REGION="$AWS_REGION" AWS_PAGER=""
if [ "$CLOUD_PROVIDER" = localstack ]; then
  # Credenciais fictícias: nunca usa as da AWS real contra o LocalStack.
  unset AWS_PROFILE AWS_SESSION_TOKEN
  export AWS_ACCESS_KEY_ID=test AWS_SECRET_ACCESS_KEY=test
  aws_cli() { aws --endpoint-url "$LOCALSTACK_ENDPOINT" "$@"; }
  identity_hint="O LocalStack não respondeu em $LOCALSTACK_ENDPOINT."
  ecr_hint="No LocalStack, o ECR exige LOCALSTACK_AUTH_TOKEN de um plano que inclua o serviço."
else
  [ -z "${AWS_ENDPOINT_URL:-}" ] || fail "AWS_ENDPOINT_URL está definida. Remova-a para publicar na AWS."
  aws_cli() { aws "$@"; }
  identity_hint="Credenciais da AWS ausentes ou expiradas. Inicie o Learner Lab e exporte as novas."
  ecr_hint="Confira se o Learner Lab permite usar o ECR."
fi

account="$(aws_cli sts get-caller-identity --query Account --output text)" || fail "$identity_hint"
echo "Destino: $CLOUD_PROVIDER, conta $account, região $AWS_REGION"

# Provisório: o repositório passa a ser criado pelo Terraform da Lambda (LAMBDA-4/LAMBDA-9).
repository_uri="$(aws_cli ecr describe-repositories --query "repositories[?repositoryName=='$ECR_REPOSITORY'].repositoryUri" --output text)" \
  || fail "Não foi possível consultar o ECR. $ecr_hint"
if [ -z "$repository_uri" ]; then
  repository_uri="$(aws_cli ecr create-repository --repository-name "$ECR_REPOSITORY" \
    --image-scanning-configuration scanOnPush=true --image-tag-mutability MUTABLE \
    --query repository.repositoryUri --output text)" \
    || fail "Não foi possível criar o repositório $ECR_REPOSITORY. $ecr_hint"
fi
registry="${repository_uri%%/*}"

password="$(aws_cli ecr get-login-password)" || fail "Não foi possível obter a senha do ECR."
printf '%s' "$password" | docker login --username AWS --password-stdin "$registry" \
  || fail "Falha no login em $registry."

metadata="$(mktemp)"
trap 'rm -f "$metadata"' EXIT
# O Lambda só aceita manifesto de imagem única. Sem provenance=false e sbom=false, o buildx publica um índice.
docker buildx build --platform linux/amd64 --provenance=false --sbom=false --target runtime \
  --build-arg VERSION="$IMAGE_TAG" --build-arg VCS_REF="$revision" \
  --metadata-file "$metadata" -t "$repository_uri:$IMAGE_TAG" --push . \
  || fail "Falha ao construir ou publicar a imagem."

digest="$(sed -n 's/.*"containerimage.digest": *"\([^"]*\)".*/\1/p' "$metadata" | head -n 1)"
[ -n "$digest" ] || fail "Imagem publicada, mas o digest não foi encontrado."
echo "Tag: $repository_uri:$IMAGE_TAG"
echo "Image URI: $repository_uri@$digest"
