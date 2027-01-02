# A rede pertence ao SOAT-Oficina-Infra-K8s e o banco ao SOAT-Oficina-Infra-DB. Contrato consumido:
# - infra-k8s: vpc_id e private_subnet_ids (ENIs da function, LAMBDA-4).
# - infra-db: db_client_security_group_id (SG da function para alcançar o banco) e
#   db_connection_string_parameter_name/arn (variável da function e permissão de leitura).
# O ID do API Gateway HTTP virá do infra-k8s quando a INFRA-4 publicar o output; a LAMBDA-4 passa a lê-lo aqui.
locals {
  # Com "aws", os atributos null ficam sem valor e as credenciais vêm das variáveis de ambiente.
  remote_state_config = {
    bucket = var.state_bucket
    region = var.aws_region

    endpoints                   = local.is_localstack ? { s3 = var.localstack_endpoint } : null
    access_key                  = local.is_localstack ? "test" : null
    secret_key                  = local.is_localstack ? "test" : null
    use_path_style              = local.is_localstack
    skip_credentials_validation = local.is_localstack
    skip_metadata_api_check     = local.is_localstack
    skip_requesting_account_id  = local.is_localstack
    skip_region_validation      = local.is_localstack
  }
}

data "terraform_remote_state" "network" {
  backend = "s3"
  config  = merge(local.remote_state_config, { key = var.network_state_key })
}

data "terraform_remote_state" "db" {
  backend = "s3"
  config  = merge(local.remote_state_config, { key = var.db_state_key })
}

data "aws_caller_identity" "current" {}

data "aws_partition" "current" {}

locals {
  name = "${var.project}-${var.environment}-auth"

  vpc_id                      = data.terraform_remote_state.network.outputs.vpc_id
  private_subnet_ids          = data.terraform_remote_state.network.outputs.private_subnet_ids
  db_client_security_group_id = data.terraform_remote_state.db.outputs.db_client_security_group_id

  db_connection_string_parameter_name = data.terraform_remote_state.db.outputs.db_connection_string_parameter_name
  db_connection_string_parameter_arn  = data.terraform_remote_state.db.outputs.db_connection_string_parameter_arn

  # Montado, e não lido com data "aws_ssm_parameter": o data source gravaria a chave no state.
  # O parâmetro é criado antes do apply pelo scripts/ensure-signing-key.
  jwt_signing_key_parameter_arn = "arn:${data.aws_partition.current.partition}:ssm:${var.aws_region}:${data.aws_caller_identity.current.account_id}:parameter${var.jwt_signing_key_parameter_name}"
}
