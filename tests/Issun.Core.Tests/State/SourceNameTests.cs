using System.Text.Json.Nodes;
using Issun.Core.State;

namespace Issun.Core.Tests.State;

public class SourceNameTests
{
    [Theory]
    [InlineData("\"Ammy\"", "Ammy")]
    [InlineData("\"  Ammy  \"", "Ammy")]
    [InlineData("\"\"", null)]
    [InlineData("\"   \"", null)]
    [InlineData("12", null)]
    [InlineData("true", null)]
    [InlineData("null", null)]
    public void App_name_is_kept_only_when_it_is_a_real_string(string json, string? expected)
    {
        var diag = new PhoneDiagnostics();
        diag.RecordSource(JsonNode.Parse(json), null);
        Assert.Equal(expected, diag.SourceName);
    }

    [Theory]
    [InlineData("\"iPhone\"", "iPhone")]
    [InlineData("\"  Kitchen iPad  \"", "Kitchen iPad")]
    [InlineData("\"   \"", null)]
    [InlineData("12", null)]
    [InlineData("null", null)]
    public void Device_name_is_kept_only_when_it_is_a_real_string(string json, string? expected)
    {
        var diag = new PhoneDiagnostics();
        diag.RecordSource(null, JsonNode.Parse(json));
        Assert.Equal(expected, diag.SourceLabel);
    }

    [Theory]
    [InlineData("Ammy", "iPhone", "Ammy on iPhone")]
    [InlineData("Ammy", null, "Ammy")]
    [InlineData(null, "iPhone", "iPhone")]
    [InlineData(null, null, null)]
    public void The_list_says_as_much_as_the_source_does(string? name, string? device, string? expected)
    {
        var diag = new PhoneDiagnostics();
        diag.RecordSource(JsonValue.Create(name), JsonValue.Create(device));
        Assert.Equal(expected, diag.SourceLabel);
    }

    [Fact]
    public void Another_source_that_sends_no_names_isnt_called_by_the_last_ones()
    {
        var diag = new PhoneDiagnostics();
        diag.RecordSource(JsonValue.Create("Ammy"), JsonValue.Create("iPhone"));
        diag.RecordSource(JsonValue.Create("Other"), null);
        Assert.Equal(("Other", "Other"), (diag.SourceName, diag.SourceLabel));
        diag.RecordSource(null, null);
        Assert.Equal((null, null), (diag.SourceName, diag.SourceLabel));
    }

    [Fact]
    public void A_long_device_name_is_clipped()
    {
        var diag = new PhoneDiagnostics();
        diag.RecordSource(null, JsonValue.Create(new string('a', 100)));
        Assert.Equal(new string('a', 64), diag.SourceLabel);
    }
}
