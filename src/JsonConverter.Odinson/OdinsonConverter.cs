using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using JsonConverter.Abstractions;
using JsonConverter.Abstractions.Extensions;
using JsonConverter.Abstractions.Models;
using Stef.Validation;

namespace JsonConverter.Odinson;

public class OdinsonConverter : IJsonConverter
{
    private readonly JsonSerializerOptions _serializerOptions;

    public OdinsonConverter()
        : this(new JsonSerializerOptions())
    {
    }

    public OdinsonConverter(JsonSerializerOptions serializerOptions)
    {
        Guard.NotNull(serializerOptions);
        _serializerOptions = new JsonSerializerOptions(serializerOptions);
    }

    public T? Deserialize<T>(Stream stream, JsonConverterOptions? options = null)
    {
        Guard.NotNull(stream);
        Guard.Condition(stream, s => s.CanRead);

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        return Deserialize<T>(reader.ReadToEnd(), options);
    }

    public async Task<T?> DeserializeAsync<T>(Stream stream, JsonConverterOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        Guard.Condition(stream, s => s.CanRead);

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        string text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return Deserialize<T>(text, options);
    }

    public T? Deserialize<T>(string text, JsonConverterOptions? options = null)
    {
        Guard.NotNull(text);

        var method = FindFromJsonMethod(typeof(T), typeof(string));
        if (method != null)
        {
            try
            {
                return (T?)method.Invoke(null, [text]);
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }
        }

        return JsonSerializer.Deserialize<T>(text, ConvertOptions(options));
    }

    public object? Deserialize(string text, Type type, JsonConverterOptions? options = null)
    {
        Guard.NotNull(text);
        Guard.NotNull(type);

        var method = FindFromJsonMethod(type, typeof(string));
        if (method != null)
        {
            try
            {
                return method.Invoke(null, [text]);
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }
        }

        return JsonSerializer.Deserialize(text, type, ConvertOptions(options));
    }

    public string Serialize(object value, JsonConverterOptions? options = null)
    {
        Guard.NotNull(value);

        var type = value.GetType();
        var toJson = Attribute.IsDefined(type, typeof(JsonAttribute), inherit: false)
            ? type.GetMethod("ToJson", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null)
            : null;
        if (toJson != null)
        {
            try
            {
                return (string)toJson.Invoke(value, null)!;
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }
        }

        return JsonSerializer.Serialize(value, value.GetType(), ConvertOptions(options));
    }

    public async Task SerializeAsync(Stream stream, object value, JsonConverterOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        Guard.Condition(stream, s => s.CanWrite);

        string json = Serialize(value, options);
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> SerializeAsync(object value, JsonConverterOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await Task.FromResult(Serialize(value, options)).ConfigureAwait(false);
    }

    public JsonType GetJsonType(Stream stream)
    {
        return JsonTypeHelper.GetJsonType(stream);
    }

    public JsonType GetJsonType(string value)
    {
        return JsonTypeHelper.GetJsonType(value);
    }

    public bool IsValidJson(Stream stream)
    {
        Guard.NotNull(stream);
        return IsValidJson(stream.ReadAsString());
    }

    public bool IsValidJson(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(input);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public async Task<bool> IsValidJsonAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        return IsValidJson(await stream.ReadAsStringAsync().ConfigureAwait(false));
    }

    public object? ConvertToDynamicJsonClass(object value, DynamicJsonClassOptions? options = null)
    {
        throw new NotSupportedException("DynamicJsonClass conversion is not implemented by the Odinson adapter.");
    }

    public object? DeserializeToDynamicJsonClass(string text, DynamicJsonClassOptions? options = null)
    {
        throw new NotSupportedException("DynamicJsonClass conversion is not implemented by the Odinson adapter.");
    }

    public T ParseJsonToken<T>(object? value, JsonConverterOptions? options = null)
    {
        if (value == null)
        {
            return default!;
        }

        if (value is T typedValue)
        {
            return typedValue;
        }

        if (value is JsonElement element)
        {
            return element.Deserialize<T>(ConvertOptions(options))!;
        }

        if (value is JsonDocument document)
        {
            return document.RootElement.Deserialize<T>(ConvertOptions(options))!;
        }

        if (value is string text)
        {
            return Deserialize<T>(text, options)!;
        }

        return Deserialize<T>(Serialize(value, options), options)!;
    }

    public object ToJsonToken(object value, JsonConverterOptions? options = null)
    {
        return value switch
        {
            JsonElement element => element,
            JsonDocument document => document.RootElement.Clone(),
            string text => JsonSerializer.Deserialize<JsonElement>(text, ConvertOptions(options)),
            _ => JsonSerializer.SerializeToElement(value, value.GetType(), ConvertOptions(options))
        };
    }

    private static MethodInfo? FindFromJsonMethod(Type type, Type parameterType)
    {
        if (!Attribute.IsDefined(type, typeof(JsonAttribute), inherit: false))
        {
            return null;
        }

        return type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(method =>
            {
                if (method.Name != "FromJson")
                {
                    return false;
                }

                var parameters = method.GetParameters();
                return parameters.Length == 1 && parameters[0].ParameterType == parameterType;
            });
    }

    private JsonSerializerOptions ConvertOptions(JsonConverterOptions? options)
    {
        var converted = new JsonSerializerOptions(_serializerOptions)
        {
            PropertyNameCaseInsensitive = options?.PropertyNameCaseInsensitive ?? _serializerOptions.PropertyNameCaseInsensitive,
            WriteIndented = options?.WriteIndented ?? _serializerOptions.WriteIndented,
            DefaultIgnoreCondition = options?.IgnoreNullValues == true
                ? System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                : _serializerOptions.DefaultIgnoreCondition
        };

        return converted;
    }
}
