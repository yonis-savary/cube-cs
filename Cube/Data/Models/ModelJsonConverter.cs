using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cube.Data.Models;

public sealed class ModelJsonConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeof(Model).IsAssignableFrom(typeToConvert);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert))!;

    sealed class Converter<TModel> : JsonConverter<TModel> where TModel : Model
    {
        public override TModel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException($"Cube does not read a [{typeof(TModel).Name}] from JSON: validate the input with {typeof(TModel).Name}.ToObjectParam() or FromRequest()");

        public override void Write(Utf8JsonWriter writer, TModel value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.ToDictionary(), options);
    }
}
