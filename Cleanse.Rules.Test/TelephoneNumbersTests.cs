using Cleanse.Rules.Groups.CtsSam.Rules;

namespace Cleanse.Rules.Test;

public class TelephoneNumbersTests
{
    [Theory]
    [InlineData("01525 000000", "01525000000")]
    [InlineData("(01525) 000-000", "01525000000")]
    [InlineData("+44 1525 000000", "01525000000")]
    [InlineData("+44 (0)1525 000000", "01525000000")]
    [InlineData("0044 1525 000000", "01525000000")]
    [InlineData("1525000000", "01525000000")]
    [InlineData("1525 000000", "01525000000")]
    [InlineData("MOB 07700 900000", "07700900000")]
    [InlineData("01525 000000 ext 23", "01525000000")]
    [InlineData("020 7946 0018", "02079460018")]
    [InlineData("015250000001 07700 900000", "07700900000")]
    [InlineData("1525000000 07700 900000", "07700900000")]
    [InlineData("01525 \uFF17\uFF11\uFF16\uFF16\uFF16\uFF16", "01525716666")]
    public void Reads_one_number_in_national_form(string value, string expected)
    {
        Assert.Equal([expected], TelephoneNumbers.In(value));
    }

    [Theory]
    [InlineData("01525 000000 07700 900000")]
    [InlineData("01525000000/07700900000")]
    [InlineData("01525 000000 or 07700 900000")]
    public void Reads_each_number_in_a_value_that_holds_two(string value)
    {
        Assert.Equal(["01525000000", "07700900000"], TelephoneNumbers.In(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("NONE")]
    [InlineData("0")]
    [InlineData("123456789")]
    [InlineData("015250000001")]
    [InlineData("00000000000")]
    [InlineData("01111111111")]
    [InlineData("00123 456789")]
    [InlineData("00353 1 234 5678")]
    [InlineData("01905 8207950795")]
    [InlineData("1525 000000 ext 23")]
    [InlineData("1111111111")]
    public void Ignores_a_value_with_no_real_number(string? value)
    {
        Assert.Empty(TelephoneNumbers.In(value));
    }

    [Fact]
    public void Reads_a_repeated_number_once()
    {
        Assert.Equal(["01525000000"], TelephoneNumbers.In("01525 000000 / 01525000000"));
    }
}
