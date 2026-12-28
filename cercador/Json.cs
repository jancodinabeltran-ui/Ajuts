using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CercadorAutonoms;

/// <summary>JSON amb els noms en minuscules i guio baix (PressupostTotal = pressupost_total).</summary>
public static class Json
{
    private static JsonSerializerOptions Opcions(bool sagnat) => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = sagnat
    };

    public static T Converteix<T>(string text) => JsonSerializer.Deserialize<T>(text, Opcions(false))!;
    public static string Escriu(object valor, bool sagnat = false) => JsonSerializer.Serialize(valor, Opcions(sagnat));
}
