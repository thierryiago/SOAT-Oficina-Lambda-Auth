variable "cloud_provider" {
  description = "Provedor de destino: \"localstack\" (desenvolvimento e homologação da infra) ou \"aws\" (AWS Academy)"
  type        = string
  default     = "localstack"

  validation {
    condition     = contains(["localstack", "aws"], var.cloud_provider)
    error_message = "cloud_provider deve ser \"localstack\" ou \"aws\"."
  }
}

variable "localstack_endpoint" {
  description = "Endpoint do LocalStack (ignorado com cloud_provider = \"aws\")"
  type        = string
  default     = "http://localhost:4566"
}

variable "aws_region" {
  description = "Região AWS"
  type        = string
  default     = "us-east-1"
}

variable "project" {
  description = "Nome do projeto (tag Project e prefixo dos recursos)"
  type        = string
  default     = "oficina"
}

variable "environment" {
  description = "Nome do ambiente (tag Environment e prefixo dos recursos)"
  type        = string
  default     = "local"
}

variable "state_bucket" {
  description = "Bucket dos states remotos do SOAT-Oficina-Infra-K8s e do SOAT-Oficina-Infra-DB (o mesmo deste backend). Na AWS Academy, oficina-tfstate-<sufixo-da-conta>"
  type        = string
  default     = "oficina-tfstate-local"

  # O padrão só existe no LocalStack. Sem esta validação, esquecer o bucket na AWS resulta num erro de acesso
  # ao S3 que não diz qual variável faltou.
  validation {
    condition     = !(var.cloud_provider == "aws" && var.state_bucket == "oficina-tfstate-local")
    error_message = "Com cloud_provider = \"aws\", informe state_bucket com o bucket do bootstrap do SOAT-Oficina-Infra-K8s na AWS Academy (oficina-tfstate-<sufixo-da-conta>), o mesmo de backend/aws.s3.tfbackend."
  }
}

variable "network_state_key" {
  description = "Key do state do repositório SOAT-Oficina-Infra-K8s"
  type        = string
  default     = "infra-k8s/terraform.tfstate"
}

variable "db_state_key" {
  description = "Key do state do repositório SOAT-Oficina-Infra-DB"
  type        = string
  default     = "infra-db/terraform.tfstate"
}

variable "jwt_signing_key_parameter_name" {
  description = "Nome do parâmetro SecureString com a chave do JWT, criado pelo scripts/ensure-signing-key deste repositório"
  type        = string
  default     = "/oficina/jwt/signing-key"

  validation {
    condition     = can(regex("^/[A-Za-z0-9_./-]*[^/]$", var.jwt_signing_key_parameter_name))
    error_message = "jwt_signing_key_parameter_name deve começar com \"/\", não terminar com \"/\" e usar apenas letras, números, \"_\", \".\", \"-\" e \"/\"."
  }
}

variable "new_relic_enabled" {
  description = "Liga a extension do New Relic na function (LAMBDA-5). Desligada por padrão, para o LocalStack não depender da license key"
  type        = bool
  default     = false
}
