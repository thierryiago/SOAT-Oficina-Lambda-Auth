# Ramo "aws" sem credenciais do Learner Lab: o provider e os states remotos são simulados.
# Prova que, na AWS Academy, nenhuma role é criada e a function usa a LabRole.

mock_provider "aws" {
  mock_data "aws_iam_role" {
    defaults = {
      arn = "arn:aws:iam::123456789012:role/LabRole"
    }
  }

  mock_data "aws_caller_identity" {
    defaults = {
      account_id = "123456789012"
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
      vpc_id             = "vpc-0aws"
      private_subnet_ids = ["subnet-0a", "subnet-0b"]
    }
  }
}

override_data {
  target = data.terraform_remote_state.db
  values = {
    outputs = {
      db_client_security_group_id         = "sg-0db"
      db_connection_string_parameter_name = "/oficina/db/connection-string"
      db_connection_string_parameter_arn  = "arn:aws:ssm:us-east-1:123456789012:parameter/oficina/db/connection-string"
    }
  }
}

variables {
  cloud_provider = "aws"
  environment    = "aws"
  state_bucket   = "oficina-tfstate-123456789012"
}

run "usa_a_labrole_sem_criar_roles" {
  command = plan

  assert {
    condition     = output.lambda_role_arn == "arn:aws:iam::123456789012:role/LabRole"
    error_message = "Na AWS Academy a function deve usar a LabRole."
  }

  assert {
    condition     = length(aws_iam_role.lambda) == 0 && length(aws_iam_role_policy.lambda_ssm) == 0 && length(aws_iam_role_policy_attachment.lambda) == 0
    error_message = "Na AWS Academy nenhuma role ou policy pode ser criada."
  }

  assert {
    condition     = output.ssm_parameter_arns[1] == "arn:aws:ssm:us-east-1:123456789012:parameter/oficina/jwt/signing-key"
    error_message = "O ARN da chave do JWT deve usar a conta e a região do provedor."
  }

  assert {
    condition     = output.private_subnet_ids == tolist(["subnet-0a", "subnet-0b"]) && output.db_client_security_group_id == "sg-0db"
    error_message = "Os valores devem vir dos states do Infra-K8s e do Infra-DB."
  }
}

run "rejeita_provedor_invalido" {
  command = plan

  variables {
    cloud_provider = "gcp"
  }

  expect_failures = [var.cloud_provider]
}

run "exige_o_bucket_do_state_na_aws" {
  command = plan

  variables {
    state_bucket = "oficina-tfstate-local"
  }

  expect_failures = [var.state_bucket]
}
