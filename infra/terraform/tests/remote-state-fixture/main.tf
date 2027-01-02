# Fixture dos states remotos: substitui o SOAT-Oficina-Infra-K8s e o SOAT-Oficina-Infra-DB em testes isolados
# desta Lambda. Só grava outputs (sem recursos), com os nomes do contrato daqueles repositórios, num único state.
#
# A key é própria, fixture/remote-state/terraform.tfstate (em localstack.s3.tfbackend, ao lado deste arquivo),
# então a fixture nunca sobrescreve os states reais infra-k8s/ e infra-db/. A raiz lê essa key com
# -var-file=tests/remote-state-fixture/root.tfvars.
#
# terraform init -backend-config=localstack.s3.tfbackend && terraform apply

terraform {
  required_version = ">= 1.10"

  backend "s3" {}
}

variable "aws_region" {
  description = "Região usada nos ARNs fictícios"
  type        = string
  default     = "us-east-1"
}

variable "account_id" {
  description = "Conta usada nos ARNs fictícios (a do LocalStack)"
  type        = string
  default     = "000000000000"
}

locals {
  db_connection_string_parameter_name = "/oficina/db/connection-string"
}

# --- Contrato do SOAT-Oficina-Infra-K8s ---

output "vpc_id" {
  description = "VPC fictícia"
  value       = "vpc-fixture0000000000"
}

output "private_subnet_ids" {
  description = "Subnets privadas fictícias"
  value       = ["subnet-fixture00000000a", "subnet-fixture00000000b"]
}

# --- Contrato do SOAT-Oficina-Infra-DB ---

output "db_client_security_group_id" {
  description = "Security group fictício dos clientes do banco"
  value       = "sg-fixture000000000000"
}

output "db_connection_string_parameter_name" {
  description = "Nome do parâmetro da connection string"
  value       = local.db_connection_string_parameter_name
}

output "db_connection_string_parameter_arn" {
  description = "ARN do parâmetro da connection string"
  value       = "arn:aws:ssm:${var.aws_region}:${var.account_id}:parameter${local.db_connection_string_parameter_name}"
}
