using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vaalytics.Mods.Forge;

/// <summary>
/// The JSON of the wire records: camelCase, read case-insensitively. A currency is written as its name and read as its name or its
/// number: LECE writes the client's messages with a serializer of its own, which writes the number. A message with a missing or
/// null member is refused; a null element inside a list is not, so whoever reads a list checks its
/// elements. The options are made per call: static ones would keep a half's collectible assembly loaded.
/// </summary>
public static class ForgeJson
{
    public static string Write<T>(T message) => JsonSerializer.Serialize(message, Options());

    public static bool TryRead<T>(string json, [NotNullWhen(true)] out T? message) where T : class
    {
        try
        {
            message = JsonSerializer.Deserialize<T>(json, Options());
        }
        catch (JsonException)
        {
            message = null;
        }
        return message is not null;
    }

    static JsonSerializerOptions Options() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new CurrencyConverter() },
    };

    // Not JsonStringEnumConverter: it reads "Augmentation, Regal" as the two values combined, which is Exalted, and any number.
    sealed class CurrencyConverter : JsonConverter<ForgeCurrency>
    {
        public override ForgeCurrency Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number)
                return reader.TryGetInt32(out int number) && Enum.IsDefined((ForgeCurrency)number) ? (ForgeCurrency)number
                    : throw new JsonException("Not a currency's number.");
            int index = reader.TokenType == JsonTokenType.String
                ? Array.IndexOf(Enum.GetNames<ForgeCurrency>(), reader.GetString())
                : -1;
            return index >= 0 ? Enum.GetValues<ForgeCurrency>()[index] : throw new JsonException("Not a currency name.");
        }

        public override void Write(Utf8JsonWriter writer, ForgeCurrency value, JsonSerializerOptions options) =>
            writer.WriteStringValue(Enum.GetName(value) ?? throw new JsonException("Not a currency."));
    }
}
