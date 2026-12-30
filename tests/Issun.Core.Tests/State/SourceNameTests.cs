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
        diag.RecordName(JsonNode.Parse(json));
        Assert.Equal(expected, diag.SourceName);
    }

    [Fact]
    public void A_push_without_a_name_keeps_the_last_one()
    {
        var diag = new PhoneDiagnostics();
        diag.RecordName(JsonValue.Create("Ammy"));
        diag.RecordName(null);
        Assert.Equal("Ammy", diag.SourceName);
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
        diag.RecordDevice(JsonNode.Parse(json));
        Assert.Equal(expected, diag.SourceDevice);
    }

    [Fact]
    public void A_push_without_a_device_keeps_the_last_one()
    {
        var diag = new PhoneDiagnostics();
        diag.RecordDevice(JsonValue.Create("iPhone"));
        diag.RecordDevice(null);
        Assert.Equal("iPhone", diag.SourceDevice);
    }

    [Fact]
    public void A_long_device_name_is_clipped()
    {
        var diag = new PhoneDiagnostics();
        diag.RecordDevice(JsonValue.Create(new string('a', 100)));
        Assert.Equal(new string('a', 64), diag.SourceDevice);
    }
}
