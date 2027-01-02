# LocalStack: a role da function é criada aqui. AWS Academy: o Learner Lab não permite criar roles, então a
# function usa a LabRole já existente na conta, que já tem as permissões de logs, VPC e SSM.
locals {
  lambda_role_arn = local.is_localstack ? aws_iam_role.lambda[0].arn : data.aws_iam_role.lab[0].arn
}

data "aws_iam_role" "lab" {
  count = local.is_localstack ? 0 : 1

  name = "LabRole"
}

data "aws_iam_policy_document" "lambda_assume" {
  statement {
    actions = ["sts:AssumeRole"]

    principals {
      type        = "Service"
      identifiers = ["lambda.amazonaws.com"]
    }
  }
}

resource "aws_iam_role" "lambda" {
  count = local.is_localstack ? 1 : 0

  name               = "${local.name}-lambda"
  assume_role_policy = data.aws_iam_policy_document.lambda_assume.json
}

# Logs no CloudWatch e ENIs nas subnets privadas.
resource "aws_iam_role_policy_attachment" "lambda" {
  for_each = local.is_localstack ? toset([
    "arn:${data.aws_partition.current.partition}:iam::aws:policy/service-role/AWSLambdaBasicExecutionRole",
    "arn:${data.aws_partition.current.partition}:iam::aws:policy/service-role/AWSLambdaVPCAccessExecutionRole",
  ]) : toset([])

  role       = aws_iam_role.lambda[0].name
  policy_arn = each.value
}

# Só os dois parâmetros que a function lê. Os SecureString usam a chave gerenciada alias/aws/ssm,
# então o kms:Decrypt fica restrito às chamadas feitas pelo SSM.
data "aws_iam_policy_document" "lambda_ssm" {
  statement {
    actions = ["ssm:GetParameter"]
    resources = [
      local.db_connection_string_parameter_arn,
      local.jwt_signing_key_parameter_arn,
    ]
  }

  statement {
    actions   = ["kms:Decrypt"]
    resources = ["*"]

    condition {
      test     = "StringEquals"
      variable = "kms:ViaService"
      values   = ["ssm.${var.aws_region}.amazonaws.com"]
    }
  }
}

resource "aws_iam_role_policy" "lambda_ssm" {
  count = local.is_localstack ? 1 : 0

  name   = "${local.name}-ssm"
  role   = aws_iam_role.lambda[0].id
  policy = data.aws_iam_policy_document.lambda_ssm.json
}
