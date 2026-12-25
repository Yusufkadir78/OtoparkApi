namespace OtoparkApi.Data;

// Redis anahtarları tek yerde durur; controller'larda farklı yazılamaz.
public static class CacheKeys
{
    public const string AvailableSpots = "parking:available_spots";
    public const string ActiveSessions = "parking:active_sessions";
}

public static class Plate
{
    // "34 abc 123" -> "34ABC123"
    public static string Normalize(string plate) =>
        new string(plate.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
}