# Contrato para a LAMBDA-4 (function, alias e rota) e a LAMBDA-5 (New Relic).

output "lambda_role_arn" {
  description = "Role da function: criada pelo Terraform no LocalStack ou a LabRole na AWS Academy"
  value       = local.lambda_role_arn
}

output "vpc_id" {
  description = "VPC da function (do state do SOAT-Oficina-Infra-K8s)"
  value       = local.vpc_id
}

output "private_subnet_ids" {
  description = "Subnets privadas das ENIs da function (do state do SOAT-Oficina-Infra-K8s)"
  value       = tolist(local.private_subnet_ids)
}

output "db_client_security_group_id" {
  description = "Security group da function para alcançar o banco (do state do SOAT-Oficina-Infra-DB)"
  value       = local.db_client_security_group_id
}

output "db_connection_string_parameter_name" {
  description = "Valor da variável DB_CONNECTION_STRING_PARAMETER da function"
  value       = local.db_connection_string_parameter_name
}

output "jwt_signing_key_parameter_name" {
  description = "Valor da variável JWT_SIGNING_KEY_PARAMETER da function"
  value       = var.jwt_signing_key_parameter_name
}

output "ssm_parameter_arns" {
  description = "ARNs que a function lê com ssm:GetParameter"
  value       = tolist([local.db_connection_string_parameter_arn, local.jwt_signing_key_parameter_arn])
}

output "new_relic_enabled" {
  description = "Se a extension do New Relic fica ligada (LAMBDA-5)"
  value       = var.new_relic_enabled
}

output "cloud_provider" {
  description = "Provedor em uso"
  value       = var.cloud_provider
}
