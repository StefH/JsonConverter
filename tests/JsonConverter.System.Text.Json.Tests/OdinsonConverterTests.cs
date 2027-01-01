#if NET10_0_OR_GREATER
using System.Text;
using FluentAssertions;
using JsonConverter.Abstractions;
using JsonConverter.Odinson;

namespace JsonConverter.System.Text.Json.Tests;

public class OdinsonConverterTests
{
    private readonly IJsonConverter _converter = new OdinsonConverter();

    [Fact]
    public void MarkedType_UsesOdinsonMethods()
    {
        var value = new MarkedOdinsonModel { FirstName = "Ada" };

        var json = _converter.Serialize(value);
        var genericResult = _converter.Deserialize<MarkedOdinsonModel>(json);
        var runtimeResult = _converter.Deserialize(json, typeof(MarkedOdinsonModel));

        json.Should().Be("{\"first_name\":\"Ada\"}");
        genericResult!.FirstName.Should().Be("Ada");
        runtimeResult.Should().BeOfType<MarkedOdinsonModel>().Which.FirstName.Should().Be("Ada");
    }

    [Fact]
    public void UnmarkedType_IgnoresMethodsWithOdinsonNames()
    {
        var value = new UnmarkedOdinsonModel { FirstName = "Ada" };

        var json = _converter.Serialize(value);
        var genericResult = _converter.Deserialize<UnmarkedOdinsonModel>(json);
        var runtimeResult = _converter.Deserialize(json, typeof(UnmarkedOdinsonModel));

        json.Should().Be("{\"FirstName\":\"Ada\"}");
        genericResult!.FirstName.Should().Be("Ada");
        runtimeResult.Should().BeOfType<UnmarkedOdinsonModel>().Which.FirstName.Should().Be("Ada");
    }

    [Fact]
    public async Task StreamMethods_RespectAttributeCheck()
    {
        using var output = new MemoryStream();
        await _converter.SerializeAsync(output, new UnmarkedOdinsonModel { FirstName = "Ada" });
        output.Position = 0;
        var result = await _converter.DeserializeAsync<UnmarkedOdinsonModel>(output);

        result!.FirstName.Should().Be("Ada");

        using var input = new MemoryStream(Encoding.UTF8.GetBytes("{\"first_name\":\"Grace\"}"));
        var marked = _converter.Deserialize<MarkedOdinsonModel>(input);
        marked!.FirstName.Should().Be("Grace");
    }
}

[global::Odinson.Json(PropertyNamingPolicy = global::System.Text.Json.Serialization.JsonKnownNamingPolicy.SnakeCaseLower)]
public partial class MarkedOdinsonModel
{
    public string? FirstName { get; set; }
}

public class UnmarkedOdinsonModel
{
    public string? FirstName { get; set; }

    public static UnmarkedOdinsonModel FromJson(string json) => throw new InvalidOperationException("Not an Odinson method.");

    public string ToJson() => throw new InvalidOperationException("Not an Odinson method.");
}
#endif
