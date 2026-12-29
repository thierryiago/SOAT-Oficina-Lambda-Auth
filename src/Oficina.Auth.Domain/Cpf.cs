using System.Diagnostics.CodeAnalysis;

namespace Oficina.Auth.Domain;

public sealed record Cpf
{
    private Cpf(string value) => Value = value;

    public string Value { get; }

    // Mesmo marcador usado nos logs da aplicação (SensitiveDataMasker). O ToString gerado pelo record exporia o CPF.
    public override string ToString() => "[CPF]";

    // Mesma regra de Customer.NormalizeDocument/IsValidCpf da aplicação, restrita a CPF.
    // char.IsDigit equivale ao Regex.Replace(value, "\\D", "") usado lá.
    public static bool TryCreate(string? value, [NotNullWhen(true)] out Cpf? cpf)
    {
        cpf = null;
        if (string.IsNullOrWhiteSpace(value)) return false;

        Span<char> digits = stackalloc char[11];
        var count = 0;
        foreach (var character in value)
        {
            if (!char.IsDigit(character)) continue;
            if (count == digits.Length) return false;
            digits[count++] = character;
        }

        if (count != 11) return false;
        var repeated = true;
        for (var i = 1; i < digits.Length; i++) repeated &= digits[i] == digits[0];
        if (repeated) return false;

        var first = CheckDigit(digits[..9], 10);
        var secondSum = first * 2;
        for (var i = 0; i < 9; i++) secondSum += (digits[i] - '0') * (11 - i);
        var second = FromRemainder(secondSum % 11);
        if (digits[9] != '0' + first || digits[10] != '0' + second) return false;

        cpf = new Cpf(new string(digits));
        return true;
    }

    private static int CheckDigit(ReadOnlySpan<char> digits, int weight)
    {
        var sum = 0;
        foreach (var digit in digits) sum += (digit - '0') * weight--;
        return FromRemainder(sum % 11);
    }

    private static int FromRemainder(int remainder) => remainder < 2 ? 0 : 11 - remainder;
}
