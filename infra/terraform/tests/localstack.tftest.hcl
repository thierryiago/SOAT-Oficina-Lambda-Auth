# Ramo "localstack" sem LocalStack: o provider e os states remotos são simulados.
# Prova que a role é criada com as duas policies gerenciadas e a leitura restrita aos dois parâmetros.

mock_provider "aws" {
  mock_resource "aws_iam_role" {
    defaults = {
      arn = "arn:aws:iam::000000000000:role/oficina-local-auth-lambda"
    }
  }

  mock_data "aws_caller_identity" {
    defaults = {
      account_id = "000000000000"
    }
  }

  mock_data "aws_partition" {
    defaults = {
      partition = "aws"
    }
  }

  mock_data "aws_iam_policy_document" {
    defaults = {
      json = "{}"
    }
  }
}

override_data {
  target = data.terraform_remote_state.network
  values = {
    outputs = {
      vpc_id             = "vpc-fixture"
      private_subnet_ids = ["subnet-a", "subnet-b"]
    }
  }
}

override_data {
  target = data.terraform_remote_state.db
  values = {
    outputs = {
      db_client_security_group_id         = "sg-fixture"
      db_connection_string_parameter_name = "/oficina/db/connection-string"
      db_connection_string_parameter_arn  = "arn:aws:ssm:us-east-1:000000000000:parameter/oficina/db/connection-string"
    }
  }
}

run "cria_a_role_da_function" {
  command = apply

  assert {
    condition     = length(aws_iam_role.lambda) == 1 && output.lambda_role_arn == aws_iam_role.lambda[0].arn
    error_message = "No LocalStack a role da function deve ser criada pelo Terraform."
  }

  assert {
    condition = toset(keys(aws_iam_role_policy_attachment.lambda)) == toset([
      "arn:aws:iam::aws:policy/service-role/AWSLambdaBasicExecutionRole",
      "arn:aws:iam::aws:policy/service-role/AWSLambdaVPCAccessExecutionRole",
    ])
    error_message = "A role precisa das policies de logs e de VPC."
  }

  assert {
    condition = output.ssm_parameter_arns == tolist([
      "arn:aws:ssm:us-east-1:000000000000:parameter/oficina/db/connection-string",
      "arn:aws:ssm:us-east-1:000000000000:parameter/oficina/jwt/signing-key",
    ])
    error_message = "A leitura do SSM deve ficar restrita aos dois parâmetros da function."
  }

  assert {
    condition     = length(data.aws_iam_role.lab) == 0 && output.new_relic_enabled == false
    error_message = "No LocalStack a LabRole não é consultada e o New Relic fica desligado por padrão."
  }
}
