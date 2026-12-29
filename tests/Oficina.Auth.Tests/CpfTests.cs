using Oficina.Auth.Domain;

namespace Oficina.Auth.Tests;

// Espelha os casos de CPF da aplicação, para as duas validações não divergirem:
// tests/Oficina.Tests/Domain/CustomerTests.cs e tests/Oficina.Api.ContractTests/Domains/Customer.cs.
public sealed class CpfTests
{
    [Theory]
    [InlineData(" 529.982.247-25 ", "52998224725")]
    [InlineData("52998224725", "52998224725")]
    [InlineData("111.444.777-35", "11144477735")]
    [InlineData("012.345.678-90", "01234567890")]
    [InlineData("086.043.100-29", "08604310029")]
    [InlineData("CPF: 529.982.247-25", "52998224725")]
    public void Accepts_and_normalizes_like_api_customer(string input, string expected)
    {
        Assert.True(Cpf.TryCreate(input, out var cpf));
        Assert.Equal(expected, cpf.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("---")]
    [InlineData("1234567890")]
    [InlineData("123456789012")]
    [InlineData("111.444.777-36")]
    [InlineData("529.982.247-35")]
    [InlineData("123.456.789-01")]
    [InlineData("11.222.333/0001-81")]
    public void Rejects_invalid_input_and_cnpj(string? input)
    {
        Assert.False(Cpf.TryCreate(input, out var cpf));
        Assert.Null(cpf);
    }

    [Theory]
    [InlineData('0')]
    [InlineData('1')]
    [InlineData('2')]
    [InlineData('3')]
    [InlineData('4')]
    [InlineData('5')]
    [InlineData('6')]
    [InlineData('7')]
    [InlineData('8')]
    [InlineData('9')]
    public void Rejects_all_repeated_digits(char digit) => Assert.False(Cpf.TryCreate(new string(digit, 11), out _));

    [Fact]
    public void Text_representation_is_masked()
    {
        Assert.True(Cpf.TryCreate("529.982.247-25", out var cpf));
        Assert.Equal("[CPF]", $"{cpf}");
    }
}
