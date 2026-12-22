namespace LogisticoWebAPI.Backend.Services;

public sealed class EventLocationSearchOptions
{
    // Trusted server configuration only; replacements must implement the Nominatim search format.
    public string BaseUrl { get; set; } = "https://nominatim.openstreetmap.org/search";
}
